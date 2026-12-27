// Opens every public page at the widths of common phones, tablets and screens. It only reads.
// The addresses come from the running site, so new guides and programmes are covered without editing this file.
// Run against a started site: node --test tests/every-page.browser.mjs (AUDIT_WEB_URL selects another address).
import test, { after, before } from 'node:test';
import assert from 'node:assert/strict';
import { launchBrowser, navigate, revealContent } from './support/browser.mjs';
import { allSites } from './support/catalogue.mjs';
import { layout } from './support/layout.mjs';
import AxeBuilder from '@axe-core/playwright';

const origin = process.env.AUDIT_WEB_URL || 'http://127.0.0.1:3200';
const api = origin + '/backend';
const read = async path => (await fetch(api + '/api/v1/' + path)).json();
const [sites, events, about, categories] = await Promise.all([allSites(api), read('events?all=true'), read('about'), read('categories')]);
const stories = await read('stories');
const only = process.env.AUDIT_ONLY && new RegExp(process.env.AUDIT_ONLY);
const paths = [
  '/', '/stories', ...stories.map(story => '/stories/' + story.id), '/sites', '/explore', '/events', '/gallery', '/about', '/contact', '/login', '/register', '/terms', '/privacy',
  '/sites?associated=true', '/sites?q=no-such-place',
  ...categories.map(item => '/sites?category=' + encodeURIComponent(item.name)),
  ...['walk', 'cultural', 'exhibition', 'awareness'].map(type => '/events?type=' + type),
  ...['site', 'event'].map(kind => '/gallery?kind=' + kind),
  ...about.map(item => '/about/' + item.slug),
  ...sites.map(item => '/sites/' + item.slug),
  ...events.items.map(item => '/events/' + item.slug),
].filter(path => !only || only.test(path));
const widths = [320, 360, 390, 414, 600, 768, 820, 1024, 1280, 1440, 1920];

let browser;
before(async () => { browser = await launchBrowser(); });
after(async () => browser?.close());

// True when the element is at least 24 × 24 px and receives a click near every corner.
const clickable = locator => locator.evaluate(element => {
  element.scrollIntoView({ block: 'center' });
  const { left, top, right, bottom, width, height } = element.getBoundingClientRect();
  if (width < 24 || height < 24) return false;
  const inset = 8;
  return [[left + inset, top + inset], [right - inset, top + inset], [left + inset, bottom - inset], [right - inset, bottom - inset]]
    .every(([x, y]) => element.contains(document.elementFromPoint(x, y)));
});

for (const path of paths) {
  test(path, async t => {
    const context = await browser.newContext({ viewport: { width: 1440, height: 900 }, reducedMotion: 'reduce' });
    const page = await context.newPage();
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    page.on('console', message => {
      // Guides ask whether the visitor is signed in. 401 is the normal answer for someone who is not.
      const signedOut = message.location().url.endsWith('/auth/me') && message.text().includes('401');
      if (message.type() === 'error' && !signedOut) errors.push(message.text() + ' ' + message.location().url);
    });
    try {
      await navigate(page, origin + path);
      await revealContent(page);

      await t.test('loads without a browser error', () => assert.deepEqual(errors, []));
      await t.test('has one main heading, a title and a description', async () => {
        assert.equal(await page.locator('h1').count(), 1);
        assert.match(await page.title(), /HeritageTrail/);
        assert.ok(await page.locator('head meta[name=description]').getAttribute('content'));
      });
      await t.test('loads every image and gives each one an alt attribute', async () => {
        const broken = await page.locator('img').evaluateAll(images => images
          .filter(image => !image.hasAttribute('alt') || (image.complete && image.currentSrc && !image.naturalWidth))
          .map(image => image.outerHTML.slice(0, 160)));
        assert.deepEqual(broken, []);
      });
      await t.test('links only to sections that exist on the page', async () => {
        const missing = await page.locator('a[href^="#"]').evaluateAll(links => links
          .map(link => link.getAttribute('href').slice(1)).filter(id => id && !document.getElementById(id)));
        assert.deepEqual(missing, []);
      });
      for (const width of widths) {
        await t.test(`fits a ${width}px screen`, async () => {
          await page.setViewportSize({ width, height: width < 700 ? 800 : 900 });
          await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done))));
          const result = await layout(page);
          assert.deepEqual(result, []);
        });
      }
      for (const width of [390, 1440]) {
        await t.test(`passes the automatic accessibility rules at ${width}px`, async () => {
          await page.setViewportSize({ width, height: 900 });
          const { violations, incomplete } = await new AxeBuilder({ page })
            .withTags(['wcag2a', 'wcag2aa', 'wcag21aa', 'wcag22aa', 'best-practice']).analyze();
          if (incomplete.length) t.diagnostic('Needs manual review: ' + incomplete.map(rule => rule.id).join(', '));
          const found = [];
          for (const rule of violations) for (const node of rule.nodes) {
            const target = node.target.join(' ');
            // The rule also counts photographs that are clipped by the moving gallery columns, so ask the browser what is really clickable.
            if (rule.id === 'target-size' && await clickable(page.locator(target))) continue;
            found.push([rule.id, target]);
          }
          assert.deepEqual(found, []);
        });
      }
    } finally { await context.close(); }
  });
}
