export async function layout(page) {
  const issues = await page.evaluate(() => {
    const issues = [], visible = el => { const r = el.getBoundingClientRect(), s = getComputedStyle(el);
      return r.width > 0 && r.height > 0 && s.visibility !== 'hidden' && s.display !== 'none'; };
    if (document.documentElement.scrollWidth > innerWidth + 1) issues.push({ rule: 'overflow', width: document.documentElement.scrollWidth, viewport: innerWidth });
    const header = document.querySelector('.site-head, .admin-top');
    const hr = header?.getBoundingClientRect();
    const headerOverlays = header && ['fixed', 'sticky'].includes(getComputedStyle(header).position);
    for (const el of document.querySelectorAll('main h2')) {
      const prev = el.previousElementSibling;
      if (prev && ['P', 'UL', 'OL'].includes(prev.tagName) && visible(el) && visible(prev) && !prev.classList.contains('eyebrow')) {
        const gap = el.getBoundingClientRect().top - prev.getBoundingClientRect().bottom;
        if (gap >= 0 && gap < 24) issues.push({ rule: 'chapter-gap', text: el.textContent.slice(0, 80), gap });
      }
    }
    const h1 = document.querySelector('h1');
    const eyebrow = h1?.parentElement.querySelector(':scope > .eyebrow:not(.count)');
    if (eyebrow && visible(eyebrow) && eyebrow.getBoundingClientRect().top > h1.getBoundingClientRect().top) issues.push({ rule: 'eyebrow-order' });
    if (hr && headerOverlays && h1 && h1.getBoundingClientRect().top < hr.bottom) issues.push({ rule: 'heading-obscured-by-header' });
    for (const el of document.querySelectorAll('button, input:not([type=hidden]), select, textarea, a.btn, a.nav-register, summary')) {
      if (!visible(el) || el.disabled || el.matches('input[type=checkbox],input[type=radio]')) continue;
      const r = el.getBoundingClientRect();
      if (Math.min(r.width, r.height) < 40) issues.push({ rule: 'project-touch-target', text: el.textContent.trim().slice(0, 50), width: r.width, height: r.height });
    }
    return issues;
  });
  for (const top of [200, 600]) {
    await page.evaluate(top => scrollTo({ top, behavior: 'instant' }), top);
    issues.push(...await page.evaluate(() => {
      const h = document.querySelector('.site-head, .admin-top');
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
  return issues;
}

export async function keyboard(page) {
  await page.evaluate(() => { document.activeElement?.blur(); scrollTo({ top: 0, behavior: 'instant' }); });
  // The links on a cover come back a moment after the page is at its top again.
  await page.waitForFunction(() => { const cover = document.querySelector('.cover'); return !cover || getComputedStyle(cover).visibility === 'visible'; });
  const candidates = await page.evaluate(() => {
    return [...document.querySelectorAll('a[href],button,input:not([type=hidden]),select,textarea,summary,[tabindex]')].flatMap((el, i) => {
      el.setAttribute('data-test-focus', String(i));
      const s = getComputedStyle(el), r = el.getBoundingClientRect();
      return el.tabIndex >= 0 && !el.disabled && el.checkVisibility() && r.width && r.height && s.visibility !== 'hidden' && !el.closest('[inert]') ? [String(i)] : [];
    });
  });
  const count = candidates.length;
  const seen = new Set(), issues = [];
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
      return { expected, key: el.getAttribute('data-test-focus'), html: el.outerHTML.slice(0, 200), outline: s.outlineStyle, width: parseFloat(s.outlineWidth), color: s.outlineColor,
        // The ring of a search goes around its whole shape, the field and its button.
        shadow: s.boxShadow === 'none' && el.matches('.search input') ? getComputedStyle(el.parentElement).boxShadow : s.boxShadow, visible: r.width > 0 && r.height > 0 && s.visibility !== 'hidden', obscured: center && !el.contains(center) && !center.contains(el) };
    });
    if (!item || seen.has(item.key)) break;
    seen.add(item.key);
    if (!item.visible || item.obscured) issues.push({ rule: 'focus-not-visible', ...item });
    if ((item.outline === 'none' || item.width < 1) && item.shadow === 'none') issues.push({ rule: 'no-focus-indicator', ...item });
    if (item.outline !== 'none' && item.color !== item.expected) issues.push({ rule: 'focus-brand-color', ...item });
  }
  const missed = candidates.filter(key => !seen.has(key));
  if (missed.length) issues.push({ rule: 'tab-order-incomplete', candidatesNotReached: missed });
  if (!seen.size) issues.push({ rule: 'no-tab-stops' });
  return issues;
}
