import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { setTimeout as delay } from 'node:timers/promises';
import { chromium } from 'playwright';
import { keyboard, layout, navigate, revealContent } from './oracles/browser.mjs';
import { allSites } from './oracles/contracts.mjs';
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

test('concurrent first visits hydrate Contact and Explore without replacing the page', async () => {
  const context = await browser.newContext();
  const errors = [];
  try {
    await Promise.all([768, 1024, 1440].map(async width => {
      for (const path of ['/contact', '/explore', '/contact', '/contact']) {
        const page = await context.newPage();
        try {
          page.on('pageerror', error => errors.push(`${path} at ${width}px: ${error.message}`));
          await page.setViewportSize({ width, height: 900 });
          const response = await page.goto(origin + path, documentReady);
          assert.equal(response?.status(), 200);
          await page.locator('main .route-content h1').first().waitFor({ state: 'visible' });
          await page.waitForLoadState('load');
        } finally { await page.close(); }
      }
    }));
    assert.deepEqual(errors, []);
  } finally { await context.close(); }
});

test('public content and cover images are available before hydration', async t => {
  const page = await browser.newPage({ javaScriptEnabled: false });
  t.after(() => page.close());
  for (const [path, heading] of [['/sites', 'Heritage Sites'], ['/sites/angkor-wat', 'Angkor Wat'], ['/gallery', 'Gallery']]) {
    const response = await page.goto(origin + path);
    assert.equal(response.status(), 200);
    assert.equal(await page.locator('main h1').innerText(), heading);
    assert.ok(await page.locator('head meta[name=description]').getAttribute('content'));
    if (path !== '/sites') {
      const cover = page.locator('main img').first();
      assert.equal(await cover.getAttribute('fetchpriority'), 'high');
      assert.notEqual(await cover.getAttribute('loading'), 'lazy');
    }
  }
});

test('Machu Picchu cover loads and decodes at desktop width', async () => {
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  try {
    await page.goto(origin + '/sites/machu-picchu', { waitUntil: 'load', timeout: 30000 });
    const cover = page.locator('main #top header img').first();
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
      // Each round loads several listings and a profile through the same web server.
      // Space out fresh sessions so this navigation test does not become a load test.
      const started = performance.now();
      const page = await browser.newPage(method === 'touch'
        ? { viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true }
        : { viewport: { width: 1366, height: 768 } });
      try {
        page.setDefaultTimeout(5200);
        const response = await page.goto(origin + '/sites', documentReady);
        assert.equal(response?.status(), 200, 'Sites response in round ' + (round + 1));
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
      const remaining = 2000 - (performance.now() - started);
      if (remaining > 0) await delay(remaining);
    }
  });
}

test('mobile home opens directly on the field guide with search in view', async t => {
  const page = await browser.newPage({ viewport: { width: 390, height: 844 }, hasTouch: true });
  t.after(() => page.close());
  await navigate(page, origin + '/');
  await page.getByRole('heading', { level: 1, name: 'Explore heritage sites' }).waitFor();
  assert.equal(await page.locator('dialog[open]').count(), 0);
  assert.ok(await page.locator('#home-search').evaluate(el => el.getBoundingClientRect().bottom <= innerHeight));
  await page.locator('#home-search').tap();
  assert.equal(await page.evaluate(() => document.activeElement.id), 'home-search');
});

test('mobile search, registration and the About landing page preserve usable targets', async () => {
  const page = await browser.newPage({ viewport: { width: 360, height: 780 }, hasTouch: true, isMobile: true });
  try {
    for (const path of ['/', '/register', '/about']) {
      await navigate(page, origin + path, 200, path);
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
    const result = await keyboard(page);
    assert.deepEqual(result.evidence.issues, []);
    const toggle = page.locator('button[aria-controls="primary-navigation"]');
    if (await toggle.isVisible()) await toggle.click();
    await page.locator('#primary-navigation a[href="/about"]').click();
    await page.waitForURL(origin + '/about', { timeout: 10000 });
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

test('Alhambra changes view by touch and keyboard and the programme time matches the calendar', async t => {
  const page = await browser.newPage({ hasTouch: true, viewport: { width: 360, height: 800 }, reducedMotion: 'reduce' });
  t.after(() => page.close());
  await navigate(page, origin + '/');
  const hero = page.locator('section[aria-labelledby="home-title"]');
  await hero.getByRole('button', { name: 'The setting' }).tap();
  await hero.getByText('Alhambra · Sabika hill').waitFor();
  assert.match(await hero.getByRole('img').getAttribute('src'), /img0/);
  await hero.getByRole('button', { name: 'The stone' }).press('Enter');
  await hero.getByText('Columns, carved surfaces and light').waitFor();
  assert.match(await hero.getByRole('img').getAttribute('src'), /alhambra-arches/);
  assert.equal(await hero.locator('time').count(), 0);
  assert.equal(await hero.locator('a[href="/events"]').count(), 1);
  const next = page.locator('#programmes a:has(time)').first();
  const href = await next.getAttribute('href');
  const start = await next.locator('time').getAttribute('datetime');
  const time = (await next.locator('time').innerText()).match(/\d{2}:\d{2}/)[0];
  await navigate(page, origin + '/events');
  const row = page.locator('main a[href="' + href + '"]');
  assert.equal(await row.locator('time').getAttribute('datetime'), start);
  assert.ok((await row.innerText()).includes(time));
  await row.click();
  await page.waitForURL(origin + href);
  await page.locator('aside li').filter({ hasText: time }).first().waitFor();
});

test('a programme closes for interest while the visitor stays on its page', async t => {
  const page = await browser.newPage();
  t.after(() => page.close());
  await navigate(page, origin + '/events');
  const next = page.locator('section').filter({ has: page.getByRole('heading', { name: 'Upcoming' }) }).locator('a:has(time)').first();
  const start = Date.parse(await next.locator('time').getAttribute('datetime'));
  const path = await next.getAttribute('href');
  await page.clock.install({ time: new Date(start - 60000) });
  await navigate(page, origin + path);
  const button = page.getByRole('button', { name: 'Register interest' });
  await button.waitFor();
  await page.clock.fastForward(60001);
  await button.waitFor({ state: 'detached' });
});

for (const kind of ['site', 'event']) {
  test('Gallery → ' + kind + ' → same photo and keyboard focus', async t => {
    const page = await browser.newPage({ reducedMotion: 'reduce' });
    page.setDefaultTimeout(9000);
    t.after(() => page.close());
    await navigate(page, origin + '/gallery');
    await page.locator('main a[href="/gallery?kind=' + kind + '"]').click();
    await page.waitForURL(origin + '/gallery?kind=' + kind);
    await page.locator('main a[aria-current="true"][href="/gallery?kind=' + kind + '"]').waitFor();
    const triggers = page.getByRole('button', { name: 'Enlarge photograph' });
    const target = await triggers.nth(1).getAttribute('id');
    const url = origin + '/gallery?kind=' + kind + '&photo=' + target.slice(6);
    await triggers.first().press('Enter');
    const viewer = page.getByRole('dialog');
    await viewer.waitFor();
    await page.keyboard.press('ArrowRight');
    await page.waitForURL(url);
    const link = viewer.getByRole('link');
    const href = await link.getAttribute('href');
    assert.ok(href.startsWith('/' + kind + 's/'));
    await link.click();
    await page.waitForURL(origin + href);
    const back = page.locator('main a[href="' + new URL(url).pathname + new URL(url).search + '"]');
    await back.waitFor();
    await page.goBack();
    await page.waitForURL(url);
    await viewer.waitFor();
    await page.keyboard.press('Escape');
    await viewer.waitFor({ state: 'detached' });
    assert.equal(await page.evaluate(() => document.activeElement.id), target);
    assert.equal(page.url(), origin + '/gallery?kind=' + kind);
    await page.goto(origin + href);
    await back.click();
    await page.waitForURL(url);
    await viewer.waitFor();
  });
}

test('Explore lists each place once and keeps associated places in their own chapter', async t => {
  const page = await browser.newPage({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 1 });
  t.after(() => page.close());
  const items = await allSites(origin + '/backend');
  await navigate(page, origin + '/explore');
  const width = await page.locator('main section figure img').first().evaluate(async image => {
    await image.decode();
    const bitmap = await createImageBitmap(image);
    const pixels = bitmap.width;
    bitmap.close();
    return pixels;
  });
  assert.ok(width > 0 && width <= 800, `Mobile cover decoded at ${width}px`);
  const places = await page.locator('main section a:has(small)').evaluateAll(links =>
    links.map(link => ({ path: link.pathname, associated: !!link.closest('#associated') })));
  const byPath = (a, b) => a.path.localeCompare(b.path);
  assert.deepEqual(places.sort(byPath), items.map(site => ({
    path: '/sites/' + site.slug, associated: site.isAssociated,
  })).sort(byPath));
  await navigate(page, origin + '/sites?q=not-a-site-12562');
  await page.getByRole('link', { name: 'Clear search and filters' }).click();
  await page.waitForURL(origin + '/sites');
  await page.locator('.site-card').first().waitFor();
});

test('text at 200% keeps the header, menu and footer usable across breakpoints', async t => {
  const page = await browser.newPage({ reducedMotion: 'reduce' });
  t.after(() => page.close());
  await navigate(page, origin + '/');
  await page.addStyleTag({ content: 'html { font-size: 200% !important }' });
  for (const width of [1440, 768, 360]) {
    await page.setViewportSize({ width, height: 960 });
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth - innerWidth), 0);
    const toggle = page.locator('button[aria-controls="primary-navigation"]');
    await toggle.click();
    await page.locator('#primary-navigation a').first().waitFor();
    assert.equal(await page.locator('#primary-navigation').evaluate(el => el.scrollWidth - el.clientWidth), 0);
    await page.keyboard.press('Escape');
    await page.locator('#primary-navigation').waitFor({ state: 'hidden' });
  }
});

test('swiping photographs respects direction, vertical scrolling and reduced motion', async t => {
  const page = await browser.newPage({ hasTouch: true, viewport: { width: 390, height: 844 } });
  t.after(() => page.close());
  async function swipe(image, dx, dy = 0) {
    await image.evaluate((node, delta) => {
      const point = (x, y) => new Touch({ identifier: 1, target: node, clientX: x, clientY: y });
      node.dispatchEvent(new TouchEvent('touchstart', { bubbles: true, touches: [point(180, 190)] }));
      node.dispatchEvent(new TouchEvent('touchend', {
        bubbles: true, changedTouches: [point(180 + delta.dx, 190 + delta.dy)],
      }));
    }, { dx, dy });
  }
  await navigate(page, origin + '/');
  const hero = page.locator('section[aria-labelledby="home-title"]');
  const image = hero.getByRole('img');
  const setting = hero.getByRole('button', { name: 'The setting' });
  await swipe(image, 60, 150);
  assert.equal(await setting.getAttribute('aria-pressed'), 'false');
  await hero.locator('picture').first().evaluate(node => {
    node.addEventListener('transitionrun', event => {
      if (event.propertyName === 'opacity') node.dataset.fadeStarted = 'yes';
    });
  });
  await swipe(image, 120);
  await hero.locator('button[aria-label="The setting"][aria-pressed=true]').waitFor();
  await hero.locator('picture[data-fade-started=yes]').waitFor({ state: 'attached' });
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await swipe(image, -120);
  await hero.locator('button[aria-label="The stone"][aria-pressed=true]').waitFor();
  assert.equal(await hero.evaluate(node => node.getAnimations({ subtree: true }).length), 0);
  await navigate(page, origin + '/gallery');
  await page.getByRole('button', { name: 'Enlarge photograph' }).first().tap();
  const viewer = page.getByRole('dialog');
  await viewer.waitFor();
  const first = page.url();
  await swipe(viewer.getByRole('img'), -120);
  await page.waitForURL(url => url.href !== first);
  await swipe(viewer.getByRole('img'), 120);
  await page.waitForURL(first);
  await viewer.getByRole('button', { name: 'Close' }).tap();
  await viewer.waitFor({ state: 'detached' });
});

test('changing gallery photographs never adds a horizontal scrollbar', async t => {
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  t.after(() => page.close());
  await navigate(page, origin + '/gallery');
  await page.getByRole('button', { name: 'Enlarge photograph' }).first().click();
  const viewer = page.getByRole('dialog');
  await viewer.waitFor();
  for (const width of [1440, 390]) {
    await page.setViewportSize({ width, height: 800 });
    for (const key of ['ArrowRight', 'ArrowLeft']) {
      const previous = page.url();
      await page.keyboard.press(key);
      await page.waitForURL(url => url.href !== previous);
      const overflow = await viewer.evaluate(async el => {
        let max = 0;
        const until = performance.now() + 350;
        do {
          await new Promise(requestAnimationFrame);
          max = Math.max(max, el.scrollWidth - el.clientWidth, document.documentElement.scrollWidth - innerWidth);
        } while (performance.now() < until);
        return max;
      });
      assert.equal(overflow, 0);
    }
  }
});

test('home defers hidden slides and distant chapters until needed', async t => {
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  t.after(() => page.close());
  page.setDefaultTimeout(9000);
  const photos = [];
  page.on('request', req => {
    if (req.resourceType() === 'image') photos.push(decodeURIComponent(req.url()));
  });
  await navigate(page, origin + '/');
  const hero = page.locator('section[aria-labelledby="home-title"]');
  await hero.locator('figure').hover();
  await hero.locator('picture img').first().evaluate(img => img.decode());
  assert.equal(await hero.locator('picture img').count(), 1);
  const rail = page.locator('section[aria-labelledby="collection-heading"]');
  assert.equal(await rail.locator('img').count(), 0);
  assert.ok(!photos.some(url => url.includes('/images/sites/alhambra/') || url.includes('/images/sites/colosseum/')));
  await hero.getByRole('button', { name: 'The setting' }).click();
  await hero.locator('button[aria-label="The setting"][aria-pressed=true]').waitFor();
  assert.equal(await hero.locator('picture img').count(), 2);
  const captions = page.locator('#discover h3');
  for (const caption of await captions.all()) {
    await caption.evaluate(el => el.scrollIntoView({ block: 'center' }));
    const image = caption.locator('..').locator('xpath=preceding-sibling::a[1]//img');
    await image.evaluate(img => img.decode());
  }
  assert.equal(await page.locator('#discover img').count(), await captions.count());
  await rail.scrollIntoViewIfNeeded();
  await rail.locator('img').first().evaluate(img => img.decode());
});

test('the hero advances on its own, yields to the visitor and never changes the destination', async t => {
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  t.after(() => page.close());
  await navigate(page, origin + '/');
  const hero = page.locator('section[aria-labelledby="home-title"]');
  const first = await hero.getByRole('img').getAttribute('alt');
  const title = hero.locator('a[href^="/sites/"]');
  const destination = await title.getAttribute('href');
  await hero.locator('figure[data-running=true]').waitFor({ timeout: 10000 });
  await page.waitForFunction(alt => document.querySelector('picture[aria-hidden=false] img')?.alt !== alt,
    first, { timeout: 9500 });
  assert.equal(await title.getAttribute('href'), destination);
  const toggle = hero.locator('.playback-toggle');
  assert.equal(await toggle.evaluate(el => getComputedStyle(el).pointerEvents), 'none');
  await hero.locator('figure').hover();
  await hero.locator('figure[data-running=false]').waitFor();
  await page.mouse.move(0, 0);
  await hero.locator('figure[data-running=true]').waitFor();
  await hero.getByRole('button', { name: 'The setting' }).focus();
  await page.keyboard.press('Shift+Tab');
  await hero.locator('figure[data-running=false]').waitFor();
  assert.ok(await toggle.evaluate(el => el.matches(':focus-visible') && getComputedStyle(el).clipPath === 'none'));
  await hero.getByRole('button', { name: 'Start slideshow' }).press('Enter');
  await hero.locator('figure[data-running=true]').waitFor();
  await page.keyboard.press('Tab');
  await hero.locator('figure[data-automatic=false]').waitFor();
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await hero.locator('button[aria-label$="slideshow"]').waitFor({ state: 'detached' });
});

test('home search opens a result directly, and clearing restores the selected photographs', async t => {
  const page = await browser.newPage({ viewport: { width: 360, height: 800 }, reducedMotion: 'reduce' });
  t.after(() => page.close());
  await navigate(page, origin + '/');
  const section = page.locator('#discover');
  const field = section.getByRole('searchbox');
  const count = await section.getByRole('link').count();
  await field.fill('zz-no-match');
  await section.getByText(/No matching sites/).waitFor();
  await field.press('Escape');
  assert.equal(await section.getByRole('link').count(), count);
  // Click as soon as the suggestion appears, including on a warm return.
  for (let visit = 0; visit < 3; visit++) {
    if (visit) await navigate(page, origin + '/');
    await field.fill('Machu');
    await section.getByRole('link', { name: /Machu Picchu/ }).click();
    await page.waitForURL(origin + '/sites/machu-picchu', documentReady);
    await page.getByRole('heading', { name: 'Machu Picchu', level: 1, exact: true }).waitFor();
  }
});

test('the collection advances without moving the page and pauses for keyboard navigation', async t => {
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  t.after(() => page.close());
  await navigate(page, origin + '/');
  const collection = page.locator('section[aria-labelledby="collection-heading"]');
  const row = collection.locator('a').first().locator('..');
  await row.evaluate(node => node.scrollIntoView({ block: 'center' }));
  const start = await page.evaluate(() => scrollY);
  await page.waitForFunction(el => el.scrollLeft > 10, await row.elementHandle(), { timeout: 9000 });
  assert.equal(await page.evaluate(() => scrollY), start);
  await collection.getByRole('button', { name: 'Next place' }).focus();
  await page.keyboard.press('Tab');
  await collection.getByRole('button', { name: 'Play collection' }).waitFor();
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await collection.locator('button[aria-label$=" collection"]').waitFor({ state: 'detached' });
  await collection.getByRole('button', { name: 'Next place' }).click();
  assert.ok(await row.evaluate(node => node.scrollLeft > 0));
});

test('a site film starts on request, keeps its captions and reserves its space', async t => {
  const page = await browser.newPage();
  t.after(() => page.close());
  await navigate(page, origin + '/sites/angkor-wat');
  const poster = page.locator('main a[aria-label^="Play "]');
  const size = await poster.boundingBox();
  assert.equal(await page.locator('video').count(), 0);
  await poster.press('Enter');
  await page.waitForFunction(() => document.querySelector('video')?.currentTime > 0);
  assert.equal(await page.locator('video[controls] track').count(), 1);
  assert.equal((await page.locator('video').boundingBox()).height, size.height);
});

test('mobile home and story chapters keep keyboard focus visible across palettes', async () => {
  for (const path of ['/', '/sites/angkor-wat']) {
    const page = await browser.newPage({ viewport: { width: 390, height: 844 }, reducedMotion: 'reduce' });
    try {
      await navigate(page, origin + path);
      const spacing = await layout(page, invariants.layout);
      assert.equal(spacing.status, 'PASS', JSON.stringify(spacing.evidence.issues));
      const focus = await keyboard(page);
      assert.equal(focus.status, 'PASS', JSON.stringify(focus.evidence.issues));
    } finally { await page.close(); }
  }
});
