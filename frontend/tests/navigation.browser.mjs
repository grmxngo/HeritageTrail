import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { chromium } from 'playwright';
import { keyboard, layout, navigate, revealContent } from './oracles/browser.mjs';
import invariants from './oracles/invariants.json' with { type: 'json' };

const origin = process.env.AUDIT_WEB_URL || 'http://127.0.0.1:3200';
let browser;
before(async () => {
  browser = await chromium.launch(process.env.CHROME_PATH
    ? { executablePath: process.env.CHROME_PATH }
    : { channel: 'chrome' });
});
after(async () => browser?.close());

// A slow image can delay window.load after the route is usable. Check media separately.
const documentReady = { waitUntil: 'domcontentloaded' };

test('Machu Picchu cover loads and decodes at desktop width', async () => {
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  try {
    await page.goto(origin + '/sites/machu-picchu', { waitUntil: 'load', timeout: 30000 });
    const cover = page.locator('main figure img[alt="Machu Picchu"]').first();
    await cover.waitFor({ state: 'visible' });
    const width = await cover.evaluate(async image => {
      await image.decode();
      return image.naturalWidth;
    });
    assert.ok(width > 0);
  } finally { await page.close(); }
});

for (const method of ['mouse', 'touch', 'keyboard']) {
  test(`filtered results → Machu Picchu → Back by ${method}, 20 fresh sessions`, async () => {
    for (let round = 0; round < 20; round++) {
      const page = await browser.newPage(method === 'touch'
        ? { viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true }
        : { viewport: { width: 1366, height: 768 } });
      try {
        page.setDefaultTimeout(5200);
        await page.goto(origin + '/sites', documentReady);
        const search = page.getByRole('searchbox');
        await search.fill('Machu');
        await search.press('Enter');
        await page.waitForURL(origin + '/sites?q=Machu', documentReady);
        const card = page.locator('.site-card[href="/sites/machu-picchu"]');
        await card.scrollIntoViewIfNeeded();
        if (method === 'touch') await card.tap();
        else if (method === 'keyboard') await card.press('Enter');
        else {
          await card.hover();
          await card.click();
        }
        // The results card already has a heading with the same name.
        await Promise.all([
          page.waitForURL(origin + '/sites/machu-picchu', documentReady),
          page.getByRole('heading', { name: 'Machu Picchu', level: 1, exact: true }).waitFor(),
        ]);
        await page.goBack(documentReady);
        await page.waitForURL(origin + '/sites?q=Machu', documentReady);
        await card.waitFor();
        assert.equal(await search.inputValue(), 'Machu');
      } finally {
        await page.close();
      }
    }
  });
}

test('the arch never forwards a tap to the hero or locks a repeat visit', async () => {
  const page = await browser.newPage({ viewport: { width: 390, height: 844 }, hasTouch: true });
  try {
    await page.goto(origin + '/');
    const skip = page.getByRole('button', { name: 'Skip the introduction' });
    await skip.waitFor({ timeout: 3000 });
    await page.touchscreen.tap(195, 422);
    await skip.waitFor({ state: 'hidden', timeout: 1000 });
    assert.equal(page.url(), origin + '/');
    assert.equal(await page.locator('html.ht-intro, dialog[open]').count(), 0);
    await page.reload();
    assert.equal(await skip.count(), 0);
  } finally {
    await page.close();
  }
});

test('mobile search, registration and the About landing page preserve usable targets', async () => {
  const page = await browser.newPage({ viewport: { width: 360, height: 780 }, hasTouch: true, isMobile: true });
  try {
    for (const path of ['/', '/register', '/about']) {
      await navigate(page, origin + path, 200, path === '/about' ? '/about/what-we-do' : path);
      await revealContent(page);
      assert.equal(await page.evaluate(() => scrollY), 0);
      const result = await layout(page, invariants.layout);
      assert.deepEqual(result.evidence.issues, [], path + ' layout');
    }
  } finally { await page.close(); }
});

test('rapid Tab through Contact and opening About from the header', async () => {
  const page = await browser.newPage({ viewport: { width: 1024, height: 800 } });
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  try {
    await navigate(page, origin + '/contact');
    const result = await keyboard(page, invariants.visualLanguage);
    assert.deepEqual(result.evidence.issues, []);
    await page.locator('#primary-navigation a[href="/about"]').click();
    await page.waitForURL(origin + '/about/what-we-do', { timeout: 10000 });
    await page.locator('main h1').waitFor();
    assert.deepEqual(errors, []);
  } finally { await page.close(); }
});

test('Contact keeps a visible focus indicator on invalid fields and in forced colors', async () => {
  const page = await browser.newPage({ reducedMotion: 'reduce' });
  try {
    await navigate(page, origin + '/contact');
    const name = page.locator('#name');
    await name.click();
    const normal = await name.evaluate(el => getComputedStyle(el).borderColor);
    await page.keyboard.press('Tab');
    assert.ok(await page.locator('#email').evaluate(el => el.matches(':focus-visible')));

    await page.locator('main form button[type=submit]').click();
    await page.locator('#contact-name-error').waitFor();
    const invalid = await name.evaluate(el => {
      const style = getComputedStyle(el);
      return {
        focused: el.matches(':focus-visible[aria-invalid=true]'),
        border: style.borderColor,
        error: getComputedStyle(document.getElementById('contact-name-error')).color,
        shadow: style.boxShadow,
      };
    });
    assert.ok(invalid.focused);
    assert.notEqual(invalid.border, normal);
    assert.equal(invalid.border, invalid.error);
    assert.ok(invalid.shadow.includes(invalid.border));

    await page.emulateMedia({ forcedColors: 'active' });
    assert.ok(await name.evaluate(el => {
      const style = getComputedStyle(el);
      return style.outlineStyle !== 'none' && parseFloat(style.outlineWidth) >= 2;
    }));
  } finally { await page.close(); }
});
