import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { setTimeout as delay } from 'node:timers/promises';
import { launchBrowser, navigate, revealContent } from './support/browser.mjs';
import { allSites } from './support/catalogue.mjs';
import { layout, keyboard } from './support/layout.mjs';

const origin = process.env.AUDIT_WEB_URL || 'http://127.0.0.1:3200';
let browser;
before(async () => {
  browser = await launchBrowser();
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
      // The gallery opens with many small photographs, so none of them is preferred.
      if (path !== '/gallery') assert.equal(await cover.getAttribute('fetchpriority'), 'high');
      assert.notEqual(await cover.getAttribute('loading'), 'lazy');
    }
  }
});

test('Machu Picchu cover loads and decodes at desktop width', async () => {
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  try {
    await page.goto(origin + '/sites/machu-picchu', { waitUntil: 'load', timeout: 30000 });
    const cover = page.locator('main .photographs-stack img').first();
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

for (const [width, height] of [[320, 712], [390, 844], [1366, 768]]) {
  test(`home fills the first screen with its photograph, the title and the search at ${width}x${height}`, async t => {
    const page = await browser.newPage({ viewport: { width, height }, hasTouch: true });
    t.after(() => page.close());
    await navigate(page, origin + '/');
    await page.getByRole('heading', { level: 1, name: 'Explore heritage sites' }).waitFor();
    assert.equal(await page.locator('dialog[open]').count(), 0);
    const frame = await page.locator('.frame').boundingBox();
    const search = page.locator('#home-search');
    const field = await search.boundingBox();
    assert.equal(await page.evaluate(() => scrollY), 0);
    assert.ok(Math.abs(frame.y + frame.height - height) < 2, 'the photograph reaches the bottom of the window');
    assert.ok(field.y + field.height < height);
    await search.tap();
    assert.equal(await page.evaluate(() => document.activeElement.id), 'home-search');
  });
}

test('schedule refresh preserves a visitor’s search and recovers after going offline', async t => {
  const page = await browser.newPage({ reducedMotion: 'reduce' });
  t.after(() => page.close());
  page.setDefaultTimeout(8000);
  await page.clock.install();
  await navigate(page, origin + '/');
  const schedule = page.locator('#programmes');
  assert.equal(await schedule.evaluate(el => el.getAnimations({ subtree: true }).length), 0);
  const search = page.locator('#home-search');
  await search.fill('Jordan');
  const refresh = () => page.waitForResponse(response =>
    response.request().headers().rsc === '1' && new URL(response.url()).pathname === '/');
  const tick = refresh();
  await page.clock.fastForward(60_001);
  assert.ok((await tick).ok());
  await page.context().setOffline(true);
  const warning = schedule.getByText(/offline/);
  await warning.waitFor();
  const reconnect = refresh();
  await page.context().setOffline(false);
  assert.ok((await reconnect).ok());
  await warning.waitFor({ state: 'hidden' });
  assert.equal(await schedule.evaluate(el => el.getAnimations({ subtree: true }).length), 0);
  assert.equal(await search.inputValue(), 'Jordan');
  assert.equal(await page.evaluate(() => document.activeElement.id), 'home-search');
});

test('mobile search, registration and the About landing page preserve usable targets', async () => {
  const page = await browser.newPage({ viewport: { width: 360, height: 780 }, hasTouch: true, isMobile: true });
  try {
    for (const path of ['/', '/register', '/about']) {
      await navigate(page, origin + path, 200, path);
      await revealContent(page);
      assert.equal(await page.evaluate(() => scrollY), 0);
      const result = await layout(page);
      assert.deepEqual(result, [], path + ' layout');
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
    assert.deepEqual(result, []);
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
    const [normal, glow] = await name.evaluate(el => [getComputedStyle(el).borderColor, getComputedStyle(el).boxShadow]);
    assert.notEqual(glow, 'none');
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
    assert.ok(invalid.shadow !== 'none' && invalid.shadow !== glow);

    await page.emulateMedia({ forcedColors: 'active' });
    assert.ok(await name.evaluate(el => {
      const style = getComputedStyle(el);
      return style.outlineStyle !== 'none' && parseFloat(style.outlineWidth) >= 2;
    }));
  } finally { await page.close(); }
});

test('programme times agree on the homepage, Events and the programme page', async t => {
  const page = await browser.newPage({ hasTouch: true, viewport: { width: 360, height: 800 }, reducedMotion: 'reduce' });
  t.after(() => page.close());
  await navigate(page, origin + '/');
  assert.equal(await page.locator('#programmes a[href="/events"]').count(), 1);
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
  await page.locator('.cover').filter({ hasText: time }).waitFor();
});

test('a programme gives the date on its cover, then the facts and the registration', async t => {
  const page = await browser.newPage({ viewport: { width: 390, height: 844 } });
  t.after(() => page.close());
  page.setDefaultTimeout(6000);
  const path = '/events/temple-walk-angkor';
  const event = await (await page.request.get(origin + '/backend/api/v1' + path)).json();
  const state = { interested: false, checkedIn: false, finished: false, registrationClosed: false };
  await page.clock.setFixedTime(new Date(Date.parse(event.registrationClosesAt) - 60000));
  await page.route('**' + path + '/interest', route => route.fulfill({ json: state }));
  await navigate(page, origin + path);
  const year = await page.locator('.cover p').innerText();
  assert.match(year, /Heritage walk, \w{3}, \d+ \w+ \d{4}, \d{2}:\d{2}/);
  const destination = await page.getByRole('link', { name: /Directions to/ }).getAttribute('href');
  assert.ok(new URL(destination).searchParams.get('destination').includes(event.venue));
  await page.getByRole('button', { name: 'Reserve a place' }).waitFor();
  assert.equal(await page.getByRole('link', { name: /Google Calendar/ }).count(), 1);
  // The page reads the state again while it is open.
  state.interested = true;
  await page.evaluate(() => document.dispatchEvent(new Event('visibilitychange')));
  await page.getByText('Your place is reserved. Come to ' + event.venue).waitFor();
  state.checkedIn = true;
  await page.evaluate(() => document.dispatchEvent(new Event('visibilitychange')));
  await page.getByText('You are checked in.').waitFor();
  assert.equal(await page.locator('main button').count(), 0);
});

test('each stop brings its own photograph while the route scrolls, in both directions', async t => {
  for (const width of [390, 1280]) {
    const page = await browser.newPage({ viewport: { width, height: 820 } });
    t.after(() => page.close());
    page.setDefaultTimeout(6000);
    await navigate(page, origin + '/events/temple-walk-angkor');
    const stops = page.locator('#route li');
    const shown = page.locator('.photographs-stack img[data-on]');
    const read = async at => {
      // Bring the stop in from below, as a reader does, until it is the current one.
      await stops.nth(at).evaluate(async stop => {
        const frame = () => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
        scrollTo({ top: stop.getBoundingClientRect().top + scrollY - innerHeight, behavior: 'instant' });
        await frame();
        for (let i = 0; i < 40 && !stop.hasAttribute('data-on'); i++) {
          scrollBy({ top: 30, behavior: 'instant' });
          await frame();
        }
      });
      await page.waitForFunction(at => {
        const stop = document.querySelectorAll('#route li')[at], images = document.querySelectorAll('.photographs-stack img[data-on]');
        return stop.hasAttribute('data-on') && images.length === 1 && images[0].dataset.key === stop.dataset.photo;
      }, at);
      return shown.getAttribute('data-key');
    };
    const first = await read(0);
    assert.notEqual(await read(1), first);
    assert.equal(await read(0), first);
    const frame = await page.locator('.frame').boundingBox();
    assert.ok(frame.y + frame.height > 80 && frame.y < 820);
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  }
});

test('reduced motion and a low window keep every stop readable', async t => {
  const page = await browser.newPage({ reducedMotion: 'reduce', viewport: { width: 820, height: 390 } });
  t.after(() => page.close());
  await navigate(page, origin + '/events/temple-walk-angkor');
  assert.equal(await page.locator('.frame').evaluate(frame => getComputedStyle(frame).position), 'relative');
  for (const stop of await page.locator('#route li').all()) {
    await stop.scrollIntoViewIfNeeded();
    assert.ok(await stop.isVisible());
  }
});

test('a programme closes for interest while the visitor stays on its page', async t => {
  const page = await browser.newPage();
  t.after(() => page.close());
  await navigate(page, origin + '/events');
  // Upcoming walks can already be past their earlier meeting deadline.
  const schedule = await page.request.get(origin + '/backend/api/v1/events');
  assert.equal(schedule.status(), 200);
  const open = (await schedule.json()).items.find(item =>
    Date.parse(item.registrationClosesAt) > Date.now() && !item.finished);
  assert.ok(open, 'The deadline test needs a programme accepting registrations');
  const next = page.locator('section').filter({ has: page.getByRole('heading', { name: 'Upcoming' }) })
    .locator('a[href="/events/' + open.slug + '"]');
  const path = await next.getAttribute('href');
  const response = await page.request.get(origin + '/backend/api/v1' + path);
  assert.equal(response.status(), 200);
  const event = await response.json();
  assert.equal(Date.parse(event.registrationClosesAt), Date.parse(event.meetingDate ?? event.startDate));
  await page.clock.install({ time: new Date(Date.parse(event.registrationClosesAt) - 60000) });
  await navigate(page, origin + path);
  const button = page.getByRole('button', { name: 'Reserve a place' });
  await button.waitFor();
  await page.clock.fastForward(60001);
  await button.waitFor({ state: 'detached' });
  await page.getByText(/Registration closed/).waitFor();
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
    await page.goBack();
    await page.waitForURL(url);
    await viewer.waitFor();
    await page.keyboard.press('Escape');
    await viewer.waitFor({ state: 'detached' });
    assert.equal(await page.evaluate(() => document.activeElement.id), target);
    assert.equal(page.url(), origin + '/gallery?kind=' + kind);
  });
}

test('Explore lists each place once and keeps associated places in their own chapter', async t => {
  const page = await browser.newPage({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 1 });
  t.after(() => page.close());
  const items = await allSites(origin + '/backend');
  await navigate(page, origin + '/explore');
  const width = await page.locator('main .photographs-stack img').first().evaluate(async image => {
    await image.decode();
    const bitmap = await createImageBitmap(image);
    const pixels = bitmap.width;
    bitmap.close();
    return pixels;
  });
  assert.ok(width > 0 && width <= 960, `Mobile cover decoded at ${width}px`);
  const places = await page.locator('main .place-list a').evaluateAll(links =>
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
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await navigate(page, origin + '/gallery');
  await page.getByRole('button', { name: 'Enlarge photograph' }).first().tap();
  const viewer = page.getByRole('dialog');
  await viewer.waitFor();
  const first = page.url();
  await swipe(viewer.getByRole('img'), 60, 150);
  assert.equal(page.url(), first);
  assert.equal(await viewer.evaluate(node => node.getAnimations({ subtree: true }).length), 0);
  await swipe(viewer.getByRole('img'), -120);
  await page.waitForURL(url => url.href !== first);
  await swipe(viewer.getByRole('img'), 120);
  await page.waitForURL(first);
  await viewer.getByRole('button', { name: 'Close' }).tap();
  await viewer.waitFor({ state: 'detached' });
});

test('a photograph of a place opens large, follows the arrows and gives the focus back', async t => {
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  t.after(() => page.close());
  page.setDefaultTimeout(9000);
  await navigate(page, origin + '/sites/petra');
  const photographs = page.locator('#photographs button');
  assert.ok(await photographs.count() > 1);
  await photographs.first().click();
  const viewer = page.getByRole('dialog', { name: 'Photograph viewer' });
  await viewer.waitFor();
  const label = await photographs.nth(1).getAttribute('aria-label');
  await page.keyboard.press('ArrowRight');
  await viewer.getByText(label.replace('Enlarge: ', ''), { exact: true }).waitFor();
  await page.keyboard.press('Escape');
  await viewer.waitFor({ state: 'detached' });
  assert.equal(await page.evaluate(() => document.activeElement.getAttribute('aria-label')), label);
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

test('the pinned photograph follows the text and the pointer, on the homepage, Explore and a guide', async t => {
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 }, reducedMotion: 'reduce' });
  t.after(() => page.close());
  const shows = key => page.waitForFunction(wanted =>
    [...document.querySelectorAll('.photographs-stack img')].at(-1)?.matches(`[data-on][data-key="${wanted}"]`), key);
  await navigate(page, origin + '/');
  const places = await page.locator('main article').evaluateAll(all => all.map(item => item.dataset.photo));
  assert.equal(new Set(places).size, 4);
  for (const key of places) {
    await page.locator(`main article[data-photo="${key}"]`).evaluate(item => scrollTo(0, item.getBoundingClientRect().top + scrollY - 200));
    await shows(key);
  }
  await navigate(page, origin + '/explore');
  const row = page.locator('.place-list a[href="/sites/taj-mahal"]');
  await row.scrollIntoViewIfNeeded();
  await row.hover();
  await shows('taj-mahal:0');
  await navigate(page, origin + '/sites/petra');
  await shows('petra:0');
  for (const [name, id, key] of [['Architecture', 'architecture', 'petra:2'], ['Location', 'visit', 'petra:0'], ['History', 'history', 'petra:1']]) {
    await page.getByRole('navigation', { name: 'In this guide' }).getByRole('link', { name }).click();
    await shows(key);
    assert.equal(await page.evaluate(() => location.hash), '#' + id);
    // The heading is not hidden under the header or the row of sections, and is whole on the screen.
    const { top, bottom } = await page.locator(`#${id}-title`).evaluate(item => item.getBoundingClientRect());
    assert.ok(top > 110 && bottom < 768, name + ' at ' + top);
  }
});

test('the photograph changes while the reader is still scrolling, and nothing dark shows in between', async t => {
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  t.after(() => page.close());
  await navigate(page, origin + '/sites/petra');
  await page.locator('.photographs-stack img[data-on]').waitFor();
  const seen = await page.evaluate(async () => {
    const end = document.querySelector('#culture').getBoundingClientRect().top + scrollY - 200;
    const during = new Set();
    let least = 1;
    while (scrollY < end) {
      scrollBy({ top: 12, behavior: 'instant' });
      await new Promise(requestAnimationFrame);
      const layers = [...document.querySelectorAll('.photographs-stack img')];
      const cover = 1 - layers.reduce((rest, image) => rest * (1 - getComputedStyle(image).opacity), 1);
      least = Math.min(least, cover);
      const shown = layers.filter(image => image.matches('[data-on]')).at(-1);
      if (shown) during.add(shown.dataset.key);
    }
    return { during: [...during], least };
  });
  for (const key of ['petra:0', 'petra:1', 'petra:2']) assert.ok(seen.during.includes(key), key + ' never came: ' + seen.during);
  assert.ok(seen.least > .99, 'the frame showed through at ' + seen.least);
});

test('a page that opens with text beside a photograph moves only the half that shows', async t => {
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  t.after(() => page.close());
  await page.addInitScript(() => addEventListener('pagereveal', event => event.viewTransition?.ready.then(() => {
    window.moved = document.querySelector('.frame').offsetWidth;
    // The form moves in its own layer, above the photograph, whose edge would cut through the words.
    const layer = part => Number(getComputedStyle(document.documentElement, `::view-transition-group(${part})`).zIndex) || 0;
    window.above = document.querySelector('.panel').style.viewTransitionName === 'text-after' && layer('text-after') > layer('photo');
  })));
  for (const from of ['/', '/sites', '/sites/petra']) {
    await navigate(page, origin + from);
    await page.getByRole('link', { name: 'Log in', exact: true }).first().click();
    await page.waitForURL('**/login*');
    assert.equal(await page.waitForFunction(() => window.moved).then(found => found.jsonValue()), 683, from);
    assert.equal(await page.evaluate(() => window.above), true, from);
    await page.waitForFunction(() => !document.querySelector('.frame').hasAttribute('data-half'));
  }
});

test('the photograph waits while the list scrolls under a resting pointer, then shows the place there', async t => {
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  t.after(() => page.close());
  await navigate(page, origin + '/explore');
  await page.locator('.place-list a').nth(2).hover();
  await page.waitForTimeout(1000);
  await page.evaluate(() => {
    window.changes = [];
    new MutationObserver(all => all.forEach(({ addedNodes }) => addedNodes.forEach(node => node.dataset?.key && window.changes.push(node.dataset.key))))
      .observe(document.querySelector('.photographs-stack'), { childList: true });
  });
  // Strokes with short rests, as a hand on a wheel makes them.
  for (let stroke = 0; stroke < 8; stroke++) {
    await page.mouse.wheel(0, 120);
    await page.waitForTimeout(280);
  }
  assert.deepEqual(await page.evaluate(() => window.changes), []);
  await page.waitForFunction(() => {
    const wanted = document.querySelector('.place-list a[data-on]')?.dataset.photo;
    return wanted && document.querySelector(`.photographs-stack img[data-on][data-key="${wanted}"]`);
  });
  assert.equal(await page.evaluate(() => window.changes.length), 1);
});

test('scrolling the homepage under a resting pointer changes the photograph once for each place', async t => {
  const page = await browser.newPage({ viewport: { width: 1920, height: 1080 } });
  t.after(() => page.close());
  await navigate(page, origin + '/');
  const links = page.locator('main article').first().locator('a[data-photo]');
  await page.locator('main article').first().scrollIntoViewIfNeeded();
  const { x, width } = await links.last().boundingBox();
  await page.evaluate(() => {
    window.seen = [];
    new MutationObserver(changes => { for (const { target } of changes) if (target.hasAttribute('data-on')) window.seen.push(target.dataset.key); })
      .observe(document.querySelector('.photographs-stack'), { subtree: true, attributes: true, attributeFilter: ['data-on'] });
  });
  await page.mouse.move(x + width / 2, 600);
  await page.waitForTimeout(500);
  await page.evaluate(() => { window.seen = []; });
  for (let step = 0; step < 24; step++) {
    await page.mouse.wheel(0, 110);
    await page.waitForTimeout(100);
  }
  await page.waitForTimeout(500);
  const seen = await page.evaluate(() => window.seen);
  assert.ok(seen.length >= 2, 'the photographs follow the text');
  assert.equal(new Set(seen).size, seen.length, seen.join(' '));
  // A pointer that moves does choose.
  const link = page.locator('main article').last().locator('a[data-photo]').last();
  await link.hover();
  await page.waitForFunction(key => document.querySelector(`.photographs-stack img[data-on][data-key="${key}"]`), await link.getAttribute('data-photo'));
});

test('a photograph opens into the guide and Back returns to the same place', async t => {
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  t.after(() => page.close());
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  await navigate(page, origin + '/explore');
  const row = page.locator('.place-list a[href="/sites/giza"]');
  await row.scrollIntoViewIfNeeded();
  await row.hover();
  await page.waitForFunction(() => document.querySelector('.photographs-stack img[data-key="giza:0"][data-on]'));
  const before = await page.evaluate(() => scrollY);
  await row.click();
  await page.waitForURL(origin + '/sites/giza');
  await page.waitForFunction(() => document.querySelector('.photographs-stack img')?.dataset.key === 'giza:0');
  await page.goBack();
  await page.waitForURL(origin + '/explore');
  await page.waitForFunction(() => document.querySelector('.place-list a[href="/sites/giza"]')?.hasAttribute('data-on'));
  assert.ok(Math.abs(await page.evaluate(() => scrollY) - before) < 3);
  // Nothing of the movement stays behind.
  await page.waitForFunction(() => !document.querySelector('[style*=view-transition], [data-half]') && !document.documentElement.className);
  assert.deepEqual(errors, []);
});

test('a press or typing during a page change is never lost', async t => {
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  t.after(() => page.close());
  const middle = async selector => {
    const box = await page.locator(selector).filter({ visible: true }).first().boundingBox();
    return [box.x + box.width / 2, box.y + box.height / 2];
  };
  await navigate(page, origin + '/login');
  const email = await middle('main input[type=email]');
  await navigate(page, origin + '/');
  const [login, explore, events] = [await middle('.nav-actions a[href="/login"]'), await middle('.nav a[href="/explore"]'), await middle('.nav a[href="/events"]')];
  // The press goes where the element will be, like a hand that already knows the page.
  const during = async (first, second, address) => {
    await page.mouse.click(...first);
    await page.waitForURL(origin + address);
    await page.waitForTimeout(150);
    await page.mouse.move(...second);
    await page.mouse.down();
    await page.waitForTimeout(60);
    await page.mouse.up();
  };
  await during(login, email, '/login');
  await page.waitForFunction(() => document.activeElement?.matches('input[type=email]'));
  await page.keyboard.type('visitor@example.com');
  assert.equal(await page.locator('main input[type=email]').inputValue(), 'visitor@example.com');
  await navigate(page, origin + '/');
  await during(explore, events, '/explore');
  await page.waitForURL(origin + '/events');
  assert.equal(await page.locator(':focus-visible').count(), 0, 'a press draws no keyboard outline');
});

test('Back from the header link to Explore shows the homepage with its own cover', async t => {
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  t.after(() => page.close());
  await navigate(page, origin + '/');
  const cover = await page.locator('.stage').getAttribute('data-first');
  await page.locator('.nav a[href="/explore"]').click();
  await page.waitForURL(origin + '/explore');
  await page.goBack();
  await page.waitForURL(origin + '/');
  await page.waitForFunction(() => document.querySelector('.photographs-stack img[data-on]'));
  assert.equal(await page.locator('[data-kept]').count(), 0);
  assert.equal(await page.locator('.photographs-stack img[data-on]').last().getAttribute('data-key'), cover);
});

test('Back to a page that was scrolled shows the photograph of that place at once, and nothing lies over the text', async t => {
  for (const viewport of [{ width: 390, height: 844 }, { width: 1366, height: 768 }]) {
    const page = await browser.newPage({ viewport });
    t.after(() => page.close());
    await page.addInitScript(() => addEventListener('pagereveal', event => event.viewTransition?.ready.then(() => {
      const kept = document.querySelector('.photograph-kept');
      const shown = [...document.querySelectorAll('.photographs-stack img[data-on]')].at(-1)?.dataset.key;
      window.atOnce = { photo: kept.style.backgroundImage ? kept.dataset.key : shown, text: document.querySelector('.panel').style.viewTransitionName };
    })));
    await navigate(page, origin + '/sites/hue-imperial-city');
    await page.evaluate(() => scrollTo(0, document.querySelector('#culture').getBoundingClientRect().bottom + scrollY - innerHeight * .9));
    const shown = () => page.evaluate(() => [...document.querySelectorAll('.photographs-stack img[data-on]')].at(-1)?.dataset.key);
    await page.waitForFunction(() => document.querySelectorAll('.photographs-stack img').length === 1 &&
      document.querySelector('.photographs-stack img[data-on]')?.dataset.key !== document.querySelector('.stage').dataset.first);
    const before = await shown();
    if (viewport.width < 800) await page.locator('.nav-toggle').click();
    await page.locator('a[href="/login"]').filter({ visible: true }).first().click();
    await page.waitForURL(origin + '/login');
    await page.waitForTimeout(1200);
    await page.goBack();
    const atOnce = await page.waitForFunction(() => window.atOnce).then(found => found.jsonValue());
    assert.deepEqual(atOnce, { photo: before, text: 'text-after' });
    await page.waitForTimeout(1500);
    assert.equal(await shown(), before);
    assert.equal(await page.locator('.photograph-kept[style*=background]').count(), 0);
  }
});

test('the menu on a phone lies over the page, and the header keeps its place on short and long pages', async t => {
  const page = await browser.newPage({ viewport: { width: 390, height: 844 } });
  t.after(() => page.close());
  await navigate(page, origin + '/explore');
  const top = () => page.locator('main').evaluate(main => main.getBoundingClientRect().top);
  const before = await top();
  await page.locator('.nav-toggle').click();
  await page.locator('.nav-open').waitFor();
  assert.equal(await top(), before);
  assert.equal(await page.evaluate(() => getComputedStyle(document.documentElement).overflowY), 'scroll');
});

test('a link to the invitation marks Invite in the row of sections', async t => {
  const page = await browser.newPage({ viewport: { width: 1920, height: 950 } });
  t.after(() => page.close());
  await page.goto(origin + '/sites/petra#share');
  await page.waitForFunction(() => document.querySelector('.sections a[data-on]')?.hash === '#share');
  await page.waitForFunction(() => document.activeElement?.matches('#share a'));
  assert.equal(await page.locator('#share a:focus-visible').count(), 0);
});

test('with reduced motion the cover fills the page and leaves before the text reaches it', async t => {
  for (const viewport of [{ width: 1366, height: 768 }, { width: 390, height: 844 }]) {
    const page = await browser.newPage({ viewport, reducedMotion: 'reduce' });
    t.after(() => page.close());
    await navigate(page, origin + '/');
    const photograph = () => page.locator('.photographs-stack img[data-on]').last().evaluate(img => {
      const box = img.getBoundingClientRect();
      return [Math.round(box.left), Math.round(box.right)];
    });
    assert.deepEqual(await photograph(), [0, viewport.width]);
    assert.equal(await page.locator('.cover').isVisible(), true);
    await page.evaluate(() => scrollTo(0, innerHeight * 1.2));
    await page.waitForFunction(() => getComputedStyle(document.querySelector('.cover')).visibility === 'hidden');
    // The visible part beside or above the text is always covered by the photograph.
    const [left, right] = await photograph();
    assert.ok(left <= 0 && right >= viewport.width / 2, `${left} to ${right}`);
  }
});

test('the moving cover never bares its edge above the text', async t => {
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, reducedMotion: 'no-preference' });
  t.after(() => page.close());
  await navigate(page, origin + '/');
  for (const part of [.3, .45, .6, .75, .9, 1.1]) {
    await page.evaluate(part => scrollTo({ top: innerHeight * part, behavior: 'instant' }), part);
    await page.waitForTimeout(100);
    const { right, panel, head } = await page.evaluate(() => ({
      right: document.querySelector('.photographs-stack img[data-on]').getBoundingClientRect().right,
      panel: document.querySelector('.panel').getBoundingClientRect().top,
      head: document.querySelector('.site-head').getBoundingClientRect().bottom,
    }));
    assert.ok(panel <= head + 1 || right >= 1439, `at ${part}: photograph ends at ${right}, text starts at ${panel}`);
  }
});

test('each chapter of a guide opens on its photograph, which always fills the page beside the text', async t => {
  for (const [width, height] of [[1440, 900], [390, 844]]) {
    const page = await browser.newPage({ viewport: { width, height }, reducedMotion: 'no-preference' });
    t.after(() => page.close());
    await navigate(page, origin + '/sites/petra');
    const seen = new Set();
    for (const id of ['history', 'architecture', 'culture']) {
      await page.locator(`.sections a[href="#${id}"]`).click();
      await page.waitForFunction(id => Math.abs(document.getElementById(id).getBoundingClientRect().top - 64) < 2, id);
      const photo = await page.locator(`#${id}`).getAttribute('data-photo');
      await page.waitForFunction(photo => document.querySelector('.photographs-stack img:last-of-type')?.dataset.key === photo, photo);
      seen.add(photo);
      const [heading, bar] = await Promise.all([page.locator(`#${id}-title`).boundingBox(), page.locator('.sections').boundingBox()]);
      assert.ok(heading.y > bar.y + bar.height && heading.y + heading.height < height, id);
      for (let step = 0; step < 6; step++) {
        await page.mouse.wheel(0, height / 4);
        await page.waitForTimeout(120);
        const edges = await page.evaluate(() => [...document.querySelectorAll('.photographs-stack img')].map(image => {
          const { left, right } = image.getBoundingClientRect();
          return [left, right];
        }));
        for (const [left, right] of edges) assert.ok(left < 1 && right > width - 1, `${id}: ${left} to ${right}`);
      }
    }
    assert.equal(seen.size, 3);
  }
});

test('the cover, search form and featured places work before hydration', async t => {
  const page = await browser.newPage({ javaScriptEnabled: false });
  t.after(() => page.close());
  await navigate(page, origin + '/');
  await page.locator('.photographs-stack img').first().evaluate(img => img.decode());
  assert.equal(await page.locator('main article').count(), 4);
  // Without a script nothing marks the current place, so none may be dimmed.
  for (const place of await page.locator('main article').all()) assert.equal(await place.evaluate(item => getComputedStyle(item).color), await page.evaluate(() => getComputedStyle(document.body).color));
  await page.locator('#home-search').fill('Huế');
  await page.locator('#home-search').press('Enter');
  await page.waitForURL(url => url.pathname === '/sites' && url.searchParams.get('q') === 'Huế');
  await page.locator('main a[href="/sites/hue-imperial-city"]').first().waitFor();
});

test('a missing home photograph leaves the guide and the search usable', async t => {
  const page = await browser.newPage({ viewport: { width: 390, height: 844 }, reducedMotion: 'reduce' });
  t.after(() => page.close());
  await page.route('**/*', route => decodeURIComponent(route.request().url()).includes('/sites/itsukushima-shrine/')
    ? route.abort() : route.continue());
  await navigate(page, origin + '/');
  await page.locator('.photographs-stack').getByText('Photograph unavailable').waitFor();
  assert.ok(await page.locator('#home-search').isVisible());
  await page.locator('main article a[href="/sites/itsukushima-shrine"]').click();
  await page.waitForURL(origin + '/sites/itsukushima-shrine');
  await page.getByRole('heading', { name: 'Itsukushima Shrine', level: 1, exact: true }).waitFor();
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

test('mobile home and guide sections keep keyboard focus visible', async () => {
  for (const path of ['/', '/sites/angkor-wat']) {
    const page = await browser.newPage({ viewport: { width: 390, height: 844 }, reducedMotion: 'reduce' });
    try {
      await navigate(page, origin + path);
      const spacing = await layout(page);
      assert.deepEqual(spacing, []);
      const focus = await keyboard(page);
      assert.deepEqual(focus, []);
    } finally { await page.close(); }
  }
});

test('the account forms are in view on a low, wide window such as a projector with large type', async t => {
  const page = await browser.newPage({ viewport: { width: 1024, height: 460 } });
  t.after(() => page.close());
  // The isolated demo disables email. Check its alternative action before testing the enabled form.
  await page.goto(origin + '/forgot-password');
  await page.getByText(/No reset link can be sent/).waitFor();
  const back = await page.getByRole('link', { name: 'Back to log in' }).boundingBox();
  assert.ok(back && back.y >= 0 && back.y + back.height <= 460, 'mail-off fallback is visible');
  await page.route('**/api/v1/contact', route => route.fulfill({ json: { mailConfigured: true } }));
  for (const path of ['/login', '/register', '/forgot-password']) {
    await page.goto(origin + path);
    const field = await page.locator('main input').first().boundingBox();
    assert.ok(field.y + field.height < 460, `${path}: the first field ends at ${field.y + field.height}px`);
    const photo = await page.locator('main .frame').boundingBox();
    assert.ok(photo.x + photo.width <= field.x, `${path}: the photograph stands beside the form`);
  }
});
