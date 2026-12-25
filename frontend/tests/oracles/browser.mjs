import fs from 'node:fs';
import { chromium } from 'playwright';
import path from 'node:path';
import AxeBuilder from '@axe-core/playwright';
import { outcome, AuditFailure } from './results.mjs';

// Honour the selected binary, otherwise use Playwright's own Chromium or the installed Chrome channel.
// HT_SHOW_BROWSER=1 opens a visible window, for a demonstration or a recording.
export function launchBrowser() {
  const headless = process.env.HT_SHOW_BROWSER !== '1';
  if (process.env.CHROME_PATH) return chromium.launch({ headless, executablePath: process.env.CHROME_PATH });
  if (fs.existsSync(chromium.executablePath())) return chromium.launch({ headless, executablePath: chromium.executablePath() });
  return chromium.launch({ headless, channel: 'chrome' });
}

export async function navigate(page, url, expectedStatus = 200, destination = new URL(url).pathname) {
  const response = await page.goto(url, { waitUntil: 'load', timeout: 30000 });
  if (!response || response.status() !== expectedStatus) throw new AuditFailure(`Expected HTTP ${expectedStatus}, received ${response?.status()} at ${url}`);
  if (new URL(page.url()).pathname !== destination) throw new AuditFailure(`Unexpected redirect: ${url} -> ${page.url()}`);
  await page.evaluate(() => document.fonts.ready);
  await page.locator('h1').first().waitFor({ state: 'visible', timeout: 10000 });
}

export async function revealContent(page) {
  const height = await page.evaluate(() => document.documentElement.scrollHeight);
  for (let y = 0; y < height; y += 700) {
    await page.evaluate(y => scrollTo({ top: y, behavior: 'instant' }), y);
    await page.waitForTimeout(40);
  }
  await page.evaluate(async () => {
    await Promise.all([...document.images].filter(i => i.complete).map(i => i.decode().catch(() => {})));
    scrollTo({ top: 0, behavior: 'instant' });
  });
  // IntersectionObserver may schedule staggered reveals after the final scroll.
  // Measure the finished text, without disabling motion or waiting on scroll timelines.
  await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve()))));
  await page.waitForFunction(() => !document.getAnimations().some(animation =>
    animation.timeline === document.timeline &&
    Number.isFinite(animation.effect?.getComputedTiming().endTime) &&
    (animation.pending || animation.playState === 'running')
  ), null, { timeout: 10000 });
}

export async function accessibility(page, cfg = { tags: ['wcag2a', 'wcag2aa', 'wcag21aa', 'wcag22aa', 'best-practice'] }) {
  const result = await new AxeBuilder({ page }).withTags(cfg.tags).analyze();
  const simplify = rule => ({ id: rule.id, impact: rule.impact, help: rule.help, helpUrl: rule.helpUrl,
    nodes: rule.nodes.map(n => ({ target: n.target, summary: n.failureSummary, html: n.html })) });
  return { status: result.violations.length ? 'FAIL' : result.incomplete.length ? 'SKIP' : 'PASS',
    evidence: { violations: result.violations.map(simplify), needsReview: result.incomplete.map(simplify),
      passedRules: result.passes.map(r => r.id), inapplicable: result.inapplicable.map(r => r.id), engine: result.testEngine } };
}

export async function layout(page, cfg) {
  const issues = await page.evaluate(cfg => {
    const issues = [], visible = el => { const r = el.getBoundingClientRect(), s = getComputedStyle(el);
      return r.width > 0 && r.height > 0 && s.visibility !== 'hidden' && s.display !== 'none'; };
    if (document.documentElement.scrollWidth > innerWidth + cfg.maxHorizontalOverflowPx) issues.push({ rule: 'overflow', width: document.documentElement.scrollWidth, viewport: innerWidth });
    const header = document.querySelector('.site-head, .admin-head');
    const hr = header?.getBoundingClientRect();
    const headerOverlays = header && ['fixed', 'sticky'].includes(getComputedStyle(header).position);
    for (const el of document.querySelectorAll('main h2')) {
      const prev = el.previousElementSibling;
      if (prev && ['P', 'UL', 'OL'].includes(prev.tagName) && visible(el) && visible(prev) && !prev.classList.contains('eyebrow')) {
        const gap = el.getBoundingClientRect().top - prev.getBoundingClientRect().bottom;
        if (gap >= 0 && gap < cfg.minChapterH2TopGapPx) issues.push({ rule: 'chapter-gap', text: el.textContent.slice(0, 80), gap });
      }
    }
    const h1 = document.querySelector('h1');
    const eyebrow = h1?.parentElement.querySelector(':scope > .eyebrow:not(.count)');
    if (cfg.enforceEyebrowAboveH1 && eyebrow && visible(eyebrow) && eyebrow.getBoundingClientRect().top > h1.getBoundingClientRect().top) issues.push({ rule: 'eyebrow-order' });
    if (hr && headerOverlays && h1 && h1.getBoundingClientRect().top < hr.bottom) issues.push({ rule: 'heading-obscured-by-header' });
    for (const el of document.querySelectorAll('button, input:not([type=hidden]), select, textarea, a.btn, a.nav-register, summary')) {
      if (!visible(el) || el.disabled || el.matches('input[type=checkbox],input[type=radio]')) continue;
      const r = el.getBoundingClientRect();
      if (Math.min(r.width, r.height) < cfg.minInteractiveTouchTargetPx) issues.push({ rule: 'project-touch-target', text: el.textContent.trim().slice(0, 50), width: r.width, height: r.height });
    }
    return issues;
  }, cfg);
  if (cfg.enforceStickyBelowHeader) {
    for (const top of [200, 600]) {
      await page.evaluate(top => scrollTo({ top, behavior: 'instant' }), top);
      issues.push(...await page.evaluate(() => {
        const h = document.querySelector('.site-head, .admin-head');
        if (!h || !['fixed', 'sticky'].includes(getComputedStyle(h).position)) return [];
        const hr = h.getBoundingClientRect();
        return [...document.querySelectorAll('main *')].filter(el => getComputedStyle(el).position === 'sticky').flatMap(el => {
          const r = el.getBoundingClientRect();
          // On a phone the pinned photograph slides partly under the header on purpose.
          if (parseFloat(getComputedStyle(el).top) < 0) return [];
          // A sidebar scrolls away normally when it reaches the end of its containing block.
          const atEnd = Math.abs(r.bottom - el.parentElement.getBoundingClientRect().bottom) < 1;
          return !atEnd && r.width && r.height && r.top < hr.bottom && r.bottom > hr.top ? [{ rule: 'sticky-overlap', element: el.tagName, top: r.top, headerBottom: hr.bottom }] : [];
        });
      }));
    }
    await page.evaluate(() => scrollTo({ top: 0, behavior: 'instant' }));
  }
  return { ...outcome(issues), evidence: { issues, touchThreshold: 'Project comfort target; WCAG target-size is checked separately by axe' } };
}

export async function visualLanguage(page, cfg) {
  return page.evaluate(cfg => {
    const issues = [], matches = {};
    for (const [selectors, kind] of [[cfg.pillSelectors, 'pill'], [cfg.cutStoneSelectors, 'cut-stone']]) {
      for (const sel of selectors) {
        const elements = [...document.querySelectorAll(sel)].filter(el => el.getClientRects().length);
        matches[sel] = elements.length;
        for (const el of elements) {
          const css = getComputedStyle(el), r = el.getBoundingClientRect();
          const radii = [css.borderTopLeftRadius, css.borderTopRightRadius, css.borderBottomLeftRadius, css.borderBottomRightRadius].map(parseFloat);
          if (kind === 'pill' && radii.some(n => n < Math.min(r.height / 2, cfg.minPillRadiusPx))) issues.push({ selector: sel, rule: 'pill-radius', radii });
          if (kind === 'cut-stone' && radii.some(n => n > cfg.maxCutStoneRadiusPx)) issues.push({ selector: sel, rule: 'container-radius', radii });
        }
      }
    }
    // A fresh installation has no queries and therefore no status pills.
    // Check the actual empty state instead of seeding a member's conversation.
    const empty = [...document.querySelectorAll('main .empty')].filter(el => el.getClientRects().length);
    matches['main .empty'] = empty.length;
    for (const el of empty) {
      const css = getComputedStyle(el);
      if (!el.textContent.trim() || Math.min(parseFloat(css.paddingTop), parseFloat(css.paddingBottom)) < parseFloat(css.fontSize)) {
        issues.push({ selector: 'main .empty', rule: 'empty-state-text-and-spacing' });
      }
    }
    return { status: Object.values(matches).every(n => n === 0) ? 'SKIP' : issues.length ? 'FAIL' : 'PASS',
      evidence: { issues, matches, reason: 'Selectors with zero matches are not tested instances; fonts verified separately using rendered platform fonts' } };
  }, cfg);
}

export async function renderedFonts(page, cfg) {
  const cdp = await page.context().newCDPSession(page);
  try {
    await cdp.send('DOM.enable'); await cdp.send('CSS.enable');
    const { root } = await cdp.send('DOM.getDocument');
    const result = [], issues = [];
    // The editorial lead and wordmark intentionally use the display face. On
    // photo or schedule pages the first paragraph may be the footer wordmark.
    const samples = [
      ['h1', cfg.headingFontFamily],
      ['main p:not(.lead-line, .card-title), main td:not(.thumb-cell), main label, main .chip, body p:not(.lead-line, .wordmark, .card-title)', cfg.bodyFontFamily],
    ];
    for (const display of ['.lead-line', '.site-foot .wordmark']) {
      if (await page.locator(display).count()) samples.push([display, cfg.headingFontFamily]);
    }
    for (const [selector, expected] of samples) {
      const { nodeId } = await cdp.send('DOM.querySelector', { nodeId: root.nodeId, selector });
      if (!nodeId) { issues.push({ selector, reason: 'No text sample found' }); continue; }
      const { fonts } = await cdp.send('CSS.getPlatformFontsForNode', { nodeId });
      result.push({ selector, expected, fonts });
      if (!fonts.some(f => f.isCustomFont && f.glyphCount > 0 && f.familyName.toLowerCase().includes(expected.toLowerCase()))) issues.push({ selector, expected, fonts });
    }
    return { ...outcome(issues), evidence: { issues, samples: result } };
  } finally { await cdp.detach(); }
}

export async function keyboard(page) {
  await page.evaluate(() => { document.activeElement?.blur(); scrollTo({ top: 0, behavior: 'instant' }); });
  // The links on a cover come back a moment after the page is at its top again.
  await page.waitForFunction(() => { const cover = document.querySelector('.cover'); return !cover || getComputedStyle(cover).visibility === 'visible'; });
  const candidates = await page.evaluate(() => {
    return [...document.querySelectorAll('a[href],button,input:not([type=hidden]),select,textarea,summary,[tabindex]')].flatMap((el, i) => {
      el.setAttribute('data-audit-focus', String(i));
      const s = getComputedStyle(el), r = el.getBoundingClientRect();
      return el.tabIndex >= 0 && !el.disabled && r.width && r.height && s.visibility !== 'hidden' && !el.closest('[inert]') ? [String(i)] : [];
    });
  });
  const count = candidates.length;
  const seen = new Set(), samples = [], issues = [];
  for (let i = 0; i < Math.min(count + 2, 120); i++) {
    await page.keyboard.press('Tab');
    const item = await page.evaluate(() => {
      const el = document.activeElement;
      if (!el || el === document.body) return null;
      const s = getComputedStyle(el), r = el.getBoundingClientRect();
      const center = document.elementFromPoint(r.x + r.width / 2, Math.min(innerHeight - 1, r.y + r.height / 2));
      // Resolve the active palette in the browser, including inherited story colours.
      const ring = s.getPropertyValue('--focus-ring').trim() || s.getPropertyValue('--accent-alt').trim();
      const swatch = document.createElement('span');
      swatch.style.color = ring;
      const expected = swatch.style.color === 'currentcolor' ? s.color : swatch.style.color;
      return { expected, key: el.getAttribute('data-audit-focus'), html: el.outerHTML.slice(0, 200), outline: s.outlineStyle, width: parseFloat(s.outlineWidth), color: s.outlineColor,
        // The ring of a search goes around its whole shape, the field and its button.
        shadow: s.boxShadow === 'none' && el.matches('.search input') ? getComputedStyle(el.parentElement).boxShadow : s.boxShadow, visible: r.width > 0 && r.height > 0 && s.visibility !== 'hidden', obscured: center && !el.contains(center) && !center.contains(el) };
    });
    if (!item || seen.has(item.key)) break;
    seen.add(item.key); samples.push(item);
    if (!item.visible || item.obscured) issues.push({ rule: 'focus-not-visible', ...item });
    if ((item.outline === 'none' || item.width < 1) && item.shadow === 'none') issues.push({ rule: 'no-focus-indicator', ...item });
    if (item.outline !== 'none' && item.color !== item.expected) issues.push({ rule: 'focus-brand-color', ...item });
  }
  const missed = candidates.filter(key => !seen.has(key));
  if (missed.length) issues.push({ rule: 'tab-order-incomplete', candidatesNotReached: missed });
  return { status: !samples.length ? 'SKIP' : issues.length ? 'FAIL' : 'PASS', evidence: { issues, tabStopsMeasured: samples.length, candidateElements: count, samples } };
}

export async function reducedMotion(page, url) {
  await page.emulateMedia({ reducedMotion: 'reduce' });
  try {
    await navigate(page, url);
    const samples = [];
    for (const position of [0, 500, 1200]) {
      await page.evaluate(y => scrollTo(0, y), position);
      await page.waitForTimeout(250);
      samples.push(await page.evaluate(() => ({
        animations: document.getAnimations().filter(a => a.playState === 'running').map(a => ({ name: a.animationName ?? a.id, target: a.effect?.target?.tagName })),
        playingVideos: [...document.querySelectorAll('video')].filter(v => !v.paused && !v.ended).map(v => v.currentSrc)
      })));
    }
    const issues = samples.flatMap(x => [...x.animations, ...x.playingVideos.map(src => ({ video: src }))]);
    return { ...outcome(issues), evidence: { issues, samples, scope: 'CSS/Web Animations and video at load and scroll; JS/canvas motion needs manual review' } };
  } finally { await page.emulateMedia({ reducedMotion: 'no-preference' }); }
}

export async function screenshot(page, directory, name) {
  fs.mkdirSync(directory, { recursive: true });
  const file = path.join(directory, `${name.replace(/[^a-z0-9_-]/gi, '_')}.png`);
  await page.screenshot({ path: file, fullPage: true, timeout: 15000 });
  return file;
}
