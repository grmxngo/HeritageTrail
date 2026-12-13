import { navigate, accessibility, layout } from './browser.mjs';
import { outcome } from './results.mjs';

export async function navigationContract(page) {
  const expected = [['/', 'Home'], ['/sites', 'Heritage Sites'], ['/explore', 'Explore'], ['/about', 'About us'], ['/events', 'Events'], ['/gallery', 'Gallery'], ['/register', 'REGISTER']];
  const actual = await page.locator('#primary-navigation a').evaluateAll(els => els.map(a => [a.getAttribute('href'), a.textContent.trim()]));
  return outcome(expected.filter(([href, text]) => !actual.some(a => a[0] === href && a[1] === text)).map(([href, text]) => ({ missing: { href, text } })));
}

export async function mobileMenu(page, url, cfg) {
  await page.setViewportSize({ width: 360, height: 780 });
  await navigate(page, url);
  const toggle = page.locator('button[aria-controls="primary-navigation"]');
  await toggle.focus(); await page.keyboard.press('Enter');
  await page.waitForFunction(() => document.querySelector('[aria-controls="primary-navigation"]')?.getAttribute('aria-expanded') === 'true');
  const expanded = await accessibility(page), geometry = await layout(page, cfg);
  await page.keyboard.press('Tab');
  const tabInMenu = await page.locator('#primary-navigation a:focus').count() === 1;
  await page.keyboard.press('Escape');
  const closed = await toggle.getAttribute('aria-expanded') === 'false' && await toggle.evaluate(el => el === document.activeElement);
  return { status: !tabInMenu || !closed || expanded.status === 'FAIL' || geometry.status === 'FAIL' ? 'FAIL' : expanded.status,
    evidence: { tabInMenu, closedByEscape: closed, accessibility: expanded, layout: geometry } };
}

export async function contrastStates(page, url) {
  await navigate(page, url);
  const control = page.locator('main button[type="submit"], main .btn, main input').filter({ visible: true }).first();
  if (!await control.count()) throw new Error('No representative interactive control');
  const { default: AxeBuilder } = await import('@axe-core/playwright');
  const samples = [];
  for (const state of ['hover', 'focus']) {
    if (state === 'hover') await control.hover(); else { await page.mouse.move(0, 0); await control.focus(); }
    await page.waitForTimeout(250);
    const result = await new AxeBuilder({ page }).withRules(['color-contrast']).analyze();
    samples.push({ state, violations: result.violations, incomplete: result.incomplete });
  }
  return { status: samples.some(s => s.violations.length) ? 'FAIL' : samples.some(s => s.incomplete.length) ? 'SKIP' : 'PASS',
    evidence: { samples, scope: 'Representative control hover/focus; full-page resting contrast is measured at every configured viewport' } };
}

export async function refusedContact(page, url) {
  let submitted = 0;
  const pattern = '**/backend/api/v1/contact';
  await page.route(pattern, async route => {
    if (route.request().method() === 'POST') { submitted++; await route.fulfill({ status: 503, contentType: 'application/json', body: '{"error":"Audit simulated outage"}' }); }
    else await route.continue();
  });
  try {
    await navigate(page, url);
    const form = page.locator('form').filter({ has: page.locator('[name="message"]') });
    await form.locator('[name="name"]').fill('Audit visitor');
    await form.locator('[name="email"]').fill('audit@example.test');
    await form.locator('[name="message"]').fill('Preserve this message after the simulated outage.');
    await form.locator('button[type="submit"]').click();
    await page.getByRole('alert').first().waitFor({ state: 'visible' });
    const preserved = await form.locator('[name="message"]').inputValue() === 'Preserve this message after the simulated outage.';
    return { ...outcome(submitted === 1 && preserved ? [] : [{ submitted, preserved }]), evidence: { submitted, preserved, requestIntercepted: true } };
  } finally { await page.unroute(pattern); }
}

export async function emptySearch(page, url) {
  await navigate(page, url + '/sites?q=__audit_no_matches_9e051a__');
  const text = await page.locator('main').innerText();
  return outcome(/no (sites|results|heritage)|nothing|couldn.t find|no matches/i.test(text) ? [] : [{ reason: 'No explicit empty-results message', text: text.slice(0, 500) }]);
}

export async function performanceSamples(browser, url, cfg) {
  const samples = [];
  for (let i = 0; i < cfg.samples; i++) {
    const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
    try {
      const page = await context.newPage();
      await page.addInitScript(() => {
        window.__auditPerf = { lcp: null, cls: 0 };
        new PerformanceObserver(list => { for (const e of list.getEntries()) window.__auditPerf.lcp = e.startTime; }).observe({ type: 'largest-contentful-paint', buffered: true });
        let sessionStart = 0, lastShift = 0, sessionScore = 0;
        new PerformanceObserver(list => { for (const e of list.getEntries()) {
          if (e.hadRecentInput) continue;
          if (e.startTime - lastShift > 1000 || e.startTime - sessionStart > 5000) { sessionStart = e.startTime; sessionScore = 0; }
          sessionScore += e.value; lastShift = e.startTime; window.__auditPerf.cls = Math.max(window.__auditPerf.cls, sessionScore);
        } }).observe({ type: 'layout-shift', buffered: true });
      });
      await navigate(page, url); await page.waitForTimeout(1500);
      samples.push(await page.evaluate(() => ({ ...window.__auditPerf,
        resourceBytes: performance.getEntriesByType('resource').reduce((n, e) => n + e.transferSize, 0),
        resourcesWithUnknownSize: performance.getEntriesByType('resource').filter(e => !e.transferSize).length,
        navigation: performance.getEntriesByType('navigation')[0]?.toJSON() })));
    } finally { await context.close(); }
  }
  const values = samples.map(s => s.lcp).filter(v => v !== null).sort((a, b) => a - b);
  const medianLcp = values[Math.floor(values.length / 2)];
  const fail = medianLcp > cfg.maxLcpMs || samples.some(s => s.cls > cfg.maxCls || s.resourceBytes > cfg.maxResourceBytes);
  return { status: values.length !== cfg.samples ? 'SKIP' : fail ? 'FAIL' : 'PASS',
    evidence: { samples, medianLcp, thresholds: cfg, limitations: 'No field INP claim. Transfer sizes of opaque/cached resources may be unavailable; video measurements depend on the sample window.' } };
}
