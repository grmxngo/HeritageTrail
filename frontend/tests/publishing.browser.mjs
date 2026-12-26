import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { test } from 'node:test';
import { launchBrowser } from './oracles/browser.mjs';

const local = port => 'http://127.0.0.1:' + (port + Number(process.env.HT_TEST_PORT_OFFSET || 0));
const web = local(3200);
const api = local(5382);

test('publication through the staff forms and the public site', async t => {
  assert.equal(process.env.HT_DISPOSABLE_STACK, '1');
  const inApi = (...args) => execFileSync('docker', ['compose', 'exec', '-T', 'api', ...args], { encoding: 'utf8' });
  inApi('sh', '-c', 'test -z "$GMAIL_ADDRESS" && test -z "$GMAIL_APP_PASSWORD"');
  const browser = await launchBrowser();
  t.after(() => browser.close());
  const editor = await browser.newPage();
  const visitor = await browser.newPage();
  const response = await visitor.request.get(web + '/sites');
  const policy = response.headers()['content-security-policy'] ?? '';
  const images = policy.split(';').map(s => s.trim()).find(s => s.startsWith('img-src '));
  assert.ok(images?.split(/\s+/).includes(local(9200)),
    'Web image policy does not include this stack’s storage origin. Rebuild web with the matching HT_S3_PUBLIC.');
  for (const page of [visitor, editor]) page.setDefaultTimeout(10000);
  const read = async path => {
    const response = await visitor.request.get(api + '/api/v1' + path);
    assert.equal(response.status(), 200, path);
    return response.json();
  };
  const field = name => editor.locator('[name="Input.' + name + '"]');
  const submit = async status => {
    const result = editor.waitForResponse(r => r.request().method() === 'POST' && r.url().startsWith(api + '/admin/'));
    await editor.locator('.admin-form button[type=submit]').click();
    const actual = (await result).status();
    await editor.waitForLoadState('domcontentloaded');
    assert.equal(actual, status, await editor.getByRole('alert').allTextContents().then(lines => lines.join(' ')));
  };
  await editor.goto(web + '/login');
  await editor.locator('[name=email]').fill('admin@heritagetrail.local');
  await editor.locator('[name=password]').fill(inApi('cat', '/data/keys/initial-admin-password').trim());
  await editor.locator('main button[type=submit]').click();
  await editor.waitForURL(web + '/admin');

  await t.test('all 32 places and 11 programmes can be saved unchanged through the rendered forms', async () => {
    for (const [section, query, count] of [['sites', '?pageSize=50', 32], ['events', '?all=true', 11]]) {
      const { items } = await read('/' + section + query);
      assert.equal(items.length, count);
      for (const item of items) {
        const path = '/' + section + '/' + item.slug;
        const before = await read(path);
        const result = await editor.evaluate(async ({ section, id }) => {
          const url = '/admin/' + section;
          const formPage = await fetch(url + '/' + id + '/edit');
          const doc = new DOMParser().parseFromString(await formPage.text(), 'text/html');
          const body = new FormData(doc.querySelector('.admin-form'));
          const response = await fetch(url, { method: 'POST', body });
          return { ok: response.ok, redirected: response.redirected };
        }, { section, id: item.id });
        assert.deepEqual(result, { ok: true, redirected: true }, path);
        const after = await read(path);
        delete before.revision;
        delete after.revision;
        // Browsers send the line breaks of a form as CRLF. Compare the text, not the line-ending style.
        const lines = value => JSON.parse(JSON.stringify(value).replaceAll('\\r\\n', '\\n'));
        assert.deepEqual(lines(after), lines(before), path);
      }
    }
  });

  await t.test('a nonexistent address is rejected and None stays unlinked for an approved photo', async () => {
    const caption = randomUUID();
    await editor.goto(api + '/admin/gallery');
    await editor.locator('#caption').fill(caption);
    await editor.locator('#imageUrl').fill('/images/sites/petra/not-in-the-catalogue.jpg');
    await submit(302);
    await editor.getByText(/verified original photograph/).waitFor();
    assert.ok(!(await read('/gallery')).some(p => p.caption === caption));
    await editor.locator('#caption').fill(caption);
    await editor.locator('#imageUrl').fill('/images/sites/petra/img0.jpg');
    await submit(302);
    const item = (await read('/gallery')).find(p => p.caption === caption);
    assert.ok(item && !item.refId && !item.refUrl);
    await visitor.goto(web + '/gallery');
    const card = visitor.locator('figure').filter({ hasText: caption });
    await card.waitFor();
    assert.equal(await card.locator('a').count(), 0);
    await card.scrollIntoViewIfNeeded();
    await card.locator('img').evaluate(img => img.decode());
  });

  await t.test('a new associated location needs a photo and its upload survives another edit', async () => {
    const slug = 'terrace-' + randomUUID();
    await editor.goto(api + '/admin/locations/new');
    await field('Category').selectOption({ index: 1 });
    await field('CountryCode').selectOption('JO');
    for (const [name, value] of Object.entries({
      Name: 'Northern Terrace', Slug: slug, Location: 'Petra', HistoricalBackground: 'A trading post',
      ArchitectureSignificance: 'Carved sandstone', CulturalBackground: 'Local craft traditions',
    })) await field(name).fill(value);
    // The form names what is missing before anything is sent.
    await editor.locator('.admin-form button[type=submit]').click();
    await editor.locator('.field-error').filter({ hasText: /photograph/ }).waitFor();
    // A message goes away as soon as its field is right.
    const told = editor.locator('.field-error[data-valmsg-for="Input.Name"]');
    await field('Name').fill('');
    await editor.locator('.admin-form button[type=submit]').click();
    await told.filter({ hasText: /./ }).waitFor();
    await field('Name').fill('Northern Terrace');
    assert.equal(await told.textContent(), '');
    assert.equal((await visitor.request.get(api + '/api/v1/sites/' + slug)).status(), 404);
    const jpg = await visitor.request.get(api + '/images/sites/petra/img0.jpg');
    await field('Photos').setInputFiles({ name: 'terrace.jpg', mimeType: 'image/jpeg', buffer: await jpg.body() });
    const notes = editor.locator('#new-photos');
    await notes.getByLabel('Describe what').fill('A carved stone facade in Petra');
    await notes.getByLabel('Photographer').fill('Test archive');
    await notes.getByLabel('Source and reuse').fill('Catalogue test fixture');
    await notes.getByLabel('Horizontal focus').fill('35');
    assert.equal(await notes.locator('img').evaluate(img => img.style.objectPosition), '35% 50%');
    await submit(302);
    const site = await read('/sites/' + slug);
    assert.equal(site.photoNotes[0].url, site.coverImage);
    assert.ok(site.isAssociated && site.coverImage === site.images[0]);
    assert.equal(site.countryCode, 'JO');
    assert.ok((await read('/sites?q=Jordan')).items.some(item => item.slug === slug));
    assert.match(site.coverImage, /^\/images\/uploads\/[a-f0-9]{32}\.webp$/);
    await editor.goto(api + '/admin/sites/' + site.id + '/edit');
    await field('Location').fill('Petra, Jordan');
    await submit(302);
    await visitor.goto(web + '/sites/' + slug);
    await visitor.getByRole('heading', { name: site.name }).waitFor();
    const cover = visitor.locator('.photographs-stack img').first();
    // The DOM resolves a relative src against the page origin. Check both the host and the exact key.
    assert.equal(await cover.evaluate(img => img.src), web + '/backend' + site.coverImage);
    assert.equal(await cover.getAttribute('alt'), 'A carved stone facade in Petra');
    assert.equal(await cover.evaluate(img => getComputedStyle(img).objectPosition), '35% 50%');
    // Photo credits stay in the record. The public guide does not print them.
    assert.equal((await read('/sites/' + slug)).photoNotes[0].credit, 'Test archive');
    await cover.evaluate(img => img.decode());
  });

  await t.test('renaming preserves the old link and the same chosen image appears on card and profile', async () => {
    const path = '/sites/topkapi-palace';
    const site = await read(path);
    const photo = site.images.find(p => p !== site.coverImage);
    await editor.goto(api + '/admin/sites/' + site.id + '/edit');
    assert.equal(await field('Slug').getAttribute('type'), 'hidden');
    await field('Name').fill('Topkapi Courtyards');
    await editor.locator('[name="Input.CoverImage"][value="' + photo + '"]').check();
    await submit(302);
    const updated = await read(path);
    assert.equal(updated.coverImage, photo);
    assert.deepEqual(updated.images, site.images);
    await editor.goto(api + (site.isAssociated ? '/admin/locations' : '/admin/sites'));
    const row = editor.locator('tr').filter({ hasText: 'Topkapi Courtyards' });
    const preview = '/images/thumbs' + photo.slice('/images'.length, -4) + '.webp';
    assert.equal(await row.locator('img.thumb').getAttribute('src'), preview);
    await visitor.goto(web + '/sites?q=Topkapi');
    const thumbnail = visitor.locator('a.site-card[href="' + path + '"] img');
    await thumbnail.scrollIntoViewIfNeeded();
    await thumbnail.evaluate(img => img.decode());
    assert.ok(decodeURIComponent(await thumbnail.getAttribute('src')).includes(preview));
    await visitor.goto(web + path);
    await visitor.getByRole('heading', { name: 'Topkapi Courtyards' }).waitFor();
    const cover = visitor.locator('.photographs-stack img').first();
    await cover.evaluate(img => img.decode());
    assert.ok(decodeURIComponent(await cover.getAttribute('src')).includes(photo));
    // The guide uses common headings. The text beneath them must still be the editor's.
    assert.equal(updated.historicalBackground, site.historicalBackground);
    for (const [id, title, text] of [
      ['history', 'Historical background', site.historicalBackground],
      ['architecture', 'Architecture and significance', site.architectureSignificance],
      ['culture', 'Culture', site.culturalBackground],
    ]) {
      assert.equal(await visitor.locator('#' + id + '-title').innerText(), title);
      assert.ok((await visitor.locator('#' + id).textContent()).includes(text.slice(0, 80)));
    }
    if (photo.endsWith('/img0.jpg')) assert.equal(await cover.getAttribute('alt'), 'Gilded decoration on a historic pistol');
    // Simulate storage disappearing after publication, even for cached optimized requests.
    await visitor.route('**/*', route => decodeURIComponent(route.request().url()).includes(photo)
      ? route.abort() : route.continue());
    await visitor.reload();
    await visitor.getByRole('heading', { name: 'Topkapi Courtyards' }).waitFor();
    await visitor.locator('#history').getByText(site.historicalBackground.slice(0, 60)).waitFor();
    await visitor.unroute('**/*');
  });

  await t.test('login across the meeting deadline returns to the closed walk without replaying interest', async () => {
    const path = '/events/temple-walk-angkor';
    const walk = await read(path);
    const guest = await browser.newPage();
    guest.setDefaultTimeout(10000);
    const email = randomUUID() + '@example.test', password = randomUUID();
    const result = await guest.request.post(api + '/api/v1/auth/register', { data: {
      name: 'Late visitor', occupation: 'Student', email, password,
    } });
    assert.equal(result.status(), 200);
    await guest.context().clearCookies();
    await guest.clock.install({ time: new Date(Date.parse(walk.registrationClosesAt) - 60000) });
    await guest.goto(web + path);
    await guest.getByRole('button', { name: 'Register interest' }).click();
    await guest.waitForURL(web + '/login?next=' + encodeURIComponent(path));
    await guest.clock.fastForward(61000);
    await guest.locator('#email').fill(email);
    await guest.locator('#password').fill(password);
    await guest.locator('main button[type=submit]').click();
    await guest.waitForURL(web + path);
    await guest.getByText(/Registration closed/).waitFor();
    const account = await guest.request.get(api + '/api/v1/account');
    assert.deepEqual((await account.json()).events, []);
    await guest.close();
  });

  await t.test('a meeting-only reschedule rejects the stale action and closes an open tab at arrival', async () => {
    const path = '/events/temple-walk-angkor';
    const walk = await read(path);
    const account = await visitor.request.post(api + '/api/v1/auth/register', { data: {
      name: 'Temple visitor', occupation: 'Student', email: randomUUID() + '@example.test', password: randomUUID(),
    } });
    assert.equal(account.status(), 200);
    await visitor.goto(web + path);
    const register = visitor.getByRole('button', { name: 'Register interest' });
    await register.waitFor();
    await editor.goto(api + '/admin/events/' + walk.id + '/edit');
    assert.equal(await field('MeetingTime').inputValue(), '06:45');
    await field('MeetingTime').fill('06:40');
    await field('ItineraryText').fill(walk.itinerary.join('\n').replace('06:45', '06:40'));
    await submit(302);
    const revised = await read(path);
    assert.equal(revised.startDate, walk.startDate);
    assert.equal(Date.parse(revised.registrationClosesAt), Date.parse(walk.meetingDate) - 300000);
    const response = visitor.waitForResponse(r => r.request().method() === 'POST' && r.url().includes('/interest'));
    await register.click();
    assert.equal((await response).status(), 400);
    await visitor.getByRole('region', { name: 'Date, place and registration' }).locator('time', { hasText: '06:40' }).waitFor();
    assert.equal((await read('/account')).events.length, 0);
    await register.click();
    await visitor.getByRole('button', { name: 'Withdraw interest' }).waitFor();
    await visitor.goto(web + '/account');
    await visitor.locator('main a[href="' + path + '"]').waitFor();
    const saved = await visitor.locator('main').innerText();
    assert.match(saved, /06:40/);
    await visitor.clock.install({ time: new Date(Date.parse(revised.registrationClosesAt) - 60000) });
    await visitor.goto(web + path);
    await visitor.getByRole('button', { name: 'Withdraw interest' }).waitFor();
    await visitor.clock.fastForward(61000);
    await visitor.getByText(/Registration closed.*You are registered/).waitFor();
    assert.equal((await read('/account')).events.length, 1);
  });

  await t.test('a long link or name wraps, so every action stays on the screen', async () => {
    const word = 'x'.repeat(80), post = { headers: { origin: web } };
    const message = 'https://maps.example/' + word;
    assert.ok((await visitor.request.post(web + '/backend/api/v1/contact', { ...post,
      data: { name: word, email: 'visitor@example.test', message, operationId: randomUUID() } })).ok());
    const guest = await browser.newContext();
    assert.ok((await guest.request.post(web + '/backend/api/v1/auth/register', { ...post,
      data: { name: word, email: randomUUID() + '@example.test', password: randomUUID(), occupation: 'Student' } })).ok());
    await guest.close();
    for (const [path, last] of [['/admin/contact', 'main .actions button'], ['/admin/members', 'main .status'], ['/admin/categories', 'main .actions button']]) {
      for (const width of [320, 1201, 1366]) {
        await editor.setViewportSize({ width, height: 800 });
        await editor.goto(web + path);
        const right = await editor.locator(last).evaluateAll(items => Math.max(...items.map(item => item.getBoundingClientRect().right)));
        assert.ok(right <= width, `${path} at ${width}px: the last action ends at ${right}px`);
        assert.equal(await editor.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth), 0, `${path} at ${width}px`);
      }
    }
  });
});
