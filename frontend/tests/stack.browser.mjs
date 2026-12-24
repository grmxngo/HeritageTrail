import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { createHash, randomUUID } from 'node:crypto';
import credits from '../../shared/media-credits.json' with { type: 'json' };
import { test } from 'node:test';
import { launchBrowser } from './oracles/browser.mjs';
import { contentContract } from './oracles/contracts.mjs';

const offset = Number(process.env.HT_TEST_PORT_OFFSET || 0);
const local = port => 'http://127.0.0.1:' + (port + offset);
const web = local(3200);
const api = local(5382);

test('private avatar survives reload and the account menu works on mobile', async t => {
  assert.equal(process.env.HT_DISPOSABLE_STACK, '1', 'An isolated test stack is required');
  const browser = await launchBrowser();
  t.after(() => browser.close());
  const page = await browser.newPage({ viewport: { width: 360, height: 800 } });
  page.setDefaultTimeout(12000);
  const response = await page.request.post(web + '/backend/api/v1/auth/register', {
    headers: { origin: web },
    data: { name: 'Test member', email: randomUUID() + '@example.test', password: randomUUID(), occupation: 'Student' },
  });
  assert.ok(response.ok());
  const errors = [];
  page.on('response', r => { if (r.url().includes('/account/avatar') && !r.ok()) errors.push(r.status()); });
  await page.goto(web + '/account');
  const button = name => page.getByRole('button', { name, exact: true });
  await button('Account menu').click();
  await page.locator('#member-menu').getByText('Account').waitFor();
  await page.keyboard.press('Escape');
  assert.ok(await button('Account menu').evaluate(el => el === document.activeElement));
  const avatar = button('Change profile photo');
  const image = await page.screenshot();
  await avatar.click();
  await page.locator('#avatar').setInputFiles({ name: 'test.png', mimeType: 'image/png', buffer: image });
  await button('Save photo').click();
  await page.getByText('Profile photo updated.').waitFor();
  await page.reload();
  await page.waitForFunction(() => document.querySelector('header button img')?.naturalWidth === 192);
  await avatar.click();
  await button('Remove photo').click();
  await button('Cancel').click();
  assert.equal(await avatar.locator('img').count(), 1);
  await avatar.click();
  await button('Remove photo').click();
  await button('Confirm removal').click();
  await page.getByText('Profile photo removed.').waitFor();
  await page.locator('header button img').waitFor({ state: 'detached' });
  assert.equal(await avatar.innerText(), 'TM');
  assert.deepEqual(errors, []);
});

test('fresh Compose stack connects members, admins, mail failure handling and S3', async t => {
  // This test writes fixtures. Run only against a disposable Compose project.
  assert.equal(process.env.HT_DISPOSABLE_STACK, '1', 'An isolated test stack is required');
  const inApi = (...args) => execFileSync('docker', ['compose', 'exec', '-T', 'api', ...args], { encoding: 'utf8' });
  inApi('sh', '-c', 'test -z "$GMAIL_ADDRESS" && test -z "$GMAIL_APP_PASSWORD"');
  const browser = await launchBrowser();
  t.after(() => browser.close());
  const visitor = await browser.newPage();
  const admin = await browser.newPage();
  for (const page of [visitor, admin]) page.setDefaultTimeout(15000);
  const id = randomUUID();
  const recipient = 'friend-' + id + '@example.test';
  const details = await contentContract(api);
  assert.equal(details.status, 'PASS', JSON.stringify(details.evidence.issues));
  assert.equal(details.evidence.counts.sites, 32);
  assert.equal(details.evidence.counts.about, 6);

  const programme = '/events/sunrise-walk-machu-picchu';
  await visitor.goto(web + programme);
  await visitor.getByRole('button', { name: 'Register interest' }).click();
  await visitor.waitForURL(web + '/login?next=' + encodeURIComponent(programme));
  await visitor.locator('main a[href^="/register"]').click();
  await visitor.waitForURL(web + '/register?next=' + encodeURIComponent(programme));
  await visitor.locator('#name').fill('Test member');
  await visitor.locator('#email').fill(id + '@example.test');
  await visitor.locator('#password').fill('Sample-' + id);
  const register = visitor.locator('main button[type="submit"]');
  await register.click();
  await visitor.locator('#reg-occupation-error').waitFor();
  assert.equal(await visitor.locator('#name').inputValue(), 'Test member');
  assert.equal(await visitor.locator('#occupations option[value="Student"]').count(), 1);
  await visitor.locator('#occupation').fill('Student');
  await register.click();
  await visitor.waitForURL(web + programme);
  // The press before login is carried out now.
  await visitor.getByRole('button', { name: 'Withdraw interest' }).waitFor();
  await visitor.goto(web + '/account');
  await visitor.getByRole('heading', { name: 'Test member' }).waitFor();
  await visitor.locator('header').getByRole('link', { name: 'Account' }).waitFor();

  // Expire an actual session after the form opens. Login must never replay a POST.
  const site = '/sites/machu-picchu';
  await visitor.goto(web + site);
  const sends = [];
  visitor.on('request', request => {
    if (request.method() === 'POST' && request.url().endsWith(site + '/invite')) sends.push(request);
  });
  const invite = visitor.getByRole('button', { name: 'Send invitation' });
  await visitor.locator('#invite-email').fill(recipient);
  await visitor.context().clearCookies();
  await invite.click();
  await visitor.getByText(/Your session expired/).waitFor();
  assert.equal(await visitor.locator('#invite-email').count(), 0);
  await visitor.locator('#email').fill(id + '@example.test');
  await visitor.locator('#password').fill('Sample-' + id);
  await visitor.locator('main button[type=submit]').click();
  await visitor.locator('#invite-email').waitFor();
  assert.equal(await visitor.locator('#invite-email').inputValue(), recipient);
  assert.equal(await visitor.evaluate(() => document.activeElement.id), 'invite-email');
  await visitor.locator('header').getByRole('link', { name: 'Account' }).waitFor();
  assert.equal(sends.length, 1);
  assert.equal((await sends[0].response()).status(), 401);

  await invite.click();
  await visitor.getByRole('alert').filter({ hasText: 'Could not deliver' }).waitFor();
  assert.equal(sends.length, 2);
  assert.equal((await sends[1].response()).status(), 503);

  await visitor.locator('main a[href="' + programme + '"]').first().click();
  await visitor.getByRole('button', { name: 'Withdraw interest' }).click();
  await visitor.getByRole('button', { name: 'Register interest' }).waitFor();
  await visitor.reload();
  await visitor.getByRole('button', { name: 'Register interest' }).click();
  await visitor.getByRole('button', { name: 'Withdraw interest' }).waitFor();
  await visitor.goto(web + '/account');
  await visitor.locator('main a[href="' + programme + '"]').waitFor();
  await visitor.locator('.invitation-list li').filter({ hasText: recipient }).getByText(/Could not be sent/).waitFor();
  await visitor.getByRole('button', { name: 'Raise a query' }).click();
  await visitor.locator('#subject').fill(id);
  await visitor.locator('#message').fill('Where does the walk begin?');
  await visitor.getByRole('button', { name: 'Send query' }).click();
  await visitor.getByText(id, { exact: true }).waitFor();

  await admin.goto(web + '/login');
  await admin.locator('[name=email]').fill('admin@heritagetrail.local');
  const password = inApi('cat', '/data/keys/initial-admin-password').trim();
  await admin.locator('[name=password]').fill(password);
  await admin.locator('main button[type=submit]').click();
  await admin.waitForURL(web + '/admin');
  await admin.goto(api + '/admin/queries');
  const query = admin.locator('article').filter({ hasText: id });
  await query.locator('[name=reply]').fill('At the visitor centre.');
  await query.locator('button[type=submit]').click();
  await admin.getByText('At the visitor centre.', { exact: false }).first().waitFor();
  await visitor.reload();
  await visitor.getByText('At the visitor centre.').waitFor();
  await admin.getByRole('alert').filter({ hasText: 'email notification could not be sent' }).waitFor();

  const other = await browser.newPage();
  await other.goto(web + '/contact');
  await other.locator('#name').fill('Visitor');
  await other.locator('#email').fill('contact-' + id + '@example.test');
  await other.locator('#message').fill('A general enquiry ' + id);
  await other.locator('main form button[type=submit]').click();
  await other.getByText(/Message sent/).waitFor();
  await other.goto(web + '/register?next=' + encodeURIComponent(site));
  await other.locator('main a[href^="/login"]').click();
  await other.waitForURL(web + '/login?next=' + encodeURIComponent(site));
  const second = { name: 'Another member', email: randomUUID() + '@example.test',
    password: 'Member-' + id, occupation: 'Student' };
  const registered = await other.request.post(api + '/api/v1/auth/register', { data: second });
  assert.equal(registered.status(), 200);
  await other.context().clearCookies();
  await other.locator('#email').fill(second.email);
  await other.locator('#password').fill(second.password);
  await other.locator('main button[type=submit]').click();
  await other.waitForURL(web + site);
  await other.goto(web + '/account');
  await other.getByRole('heading', { name: second.name }).waitFor();
  assert.equal(await other.getByText(id, { exact: false }).count(), 0);
  await other.close();

  await admin.goto(api + '/admin/about/what-we-do');
  await admin.locator('textarea[name="Page.Content"]').fill('Updated by the organisation ' + id);
  await admin.locator('.admin-form button[type=submit]').click();
  await admin.waitForURL(api + '/admin/about');
  await visitor.goto(web + '/about/what-we-do');
  await visitor.getByText('Updated by the organisation ' + id).waitFor();

  await admin.goto(api + '/admin/gallery');
  const photo = await visitor.request.get(api + '/images/sites/petra/img0.jpg');
  assert.equal(photo.status(), 200);
  await admin.locator('#photo').setInputFiles({ name: 'petra.jpg', mimeType: 'image/jpeg', buffer: await photo.body() });
  await admin.locator('#caption').fill(id);
  await admin.getByRole('button', { name: 'Add image' }).click();
  await admin.getByText(id, { exact: true }).first().waitFor();
  const gallery = await visitor.request.get(api + '/api/v1/gallery');
  const uploaded = (await gallery.json()).find(item => item.caption === id);
  assert.ok(uploaded);
  assert.match(uploaded.imageUrl, /^\/images\/uploads\/[a-f0-9]{32}\.webp$/);
  const object = local(9200) + '/heritagetrail/' + uploaded.imageUrl.split('/').at(-1);
  await visitor.goto(web + '/gallery');
  const added = visitor.locator('figure').filter({ hasText: id });
  await added.waitFor();
  assert.equal(await added.locator('a').count(), 0);
  const image = await visitor.request.get(web + '/backend' + uploaded.imageUrl);
  assert.equal(image.status(), 200);
  assert.deepEqual(await image.body(), await (await visitor.request.get(object)).body());
  assert.equal(image.headers()['content-type'], 'image/webp');

  const row = admin.locator('.gallery-item').filter({ hasText: id });
  await row.getByRole('button', { name: 'Delete' }).click();
  await admin.locator('dialog.question[open]').getByRole('button', { name: 'Delete' }).click();
  await admin.getByRole('status').filter({ hasText: 'Image removed' }).waitFor();
  assert.equal(await row.count(), 0);
  const removed = await visitor.request.get(web + '/backend' + uploaded.imageUrl);
  assert.ok([403, 404].includes((await visitor.request.get(object)).status()));
  assert.ok([403, 404].includes(removed.status()), 'Unreferenced image must no longer be publicly readable');
});

test('the installed catalogue serves every credited file and supports video seeking', async () => {
  const files = Object.entries(credits).flatMap(([path, credit]) =>
    Object.entries({ [path]: credit.sha256, ...credit.derivatives }));
  const photo = api + files[0][0];
  const head = await fetch(photo, { method: 'HEAD' });
  assert.equal(head.status, 200);
  assert.match(head.headers.get('cache-control'), /max-age=86400/);
  const tag = head.headers.get('etag');
  assert.ok(tag);
  assert.equal((await fetch(photo, { headers: { 'If-None-Match': tag } })).status, 304);
  for (const [path, hash] of files) {
    const response = await fetch(api + path);
    assert.equal(response.status, 200, path);
    const mime = path.endsWith('.jpg') ? 'image/jpeg' : path.endsWith('.webm') ? 'video/webm' : 'image/webp';
    assert.equal(response.headers.get('content-type'), mime, path);
    const bytes = Buffer.from(await response.arrayBuffer());
    assert.equal(createHash('sha256').update(bytes).digest('hex'), hash, path);
    if (mime === 'video/webm') {
      const seek = await fetch(web + '/backend' + path, { headers: { Range: 'bytes=20-39' } });
      assert.equal(seek.status, 206, path);
      assert.deepEqual(Buffer.from(await seek.arrayBuffer()), bytes.subarray(20, 40));
    }
  }
});

test('two tabs, rejected edits and a reschedule preserve the intended data', async t => {
  // This case changes seeded records. It belongs at the end of a disposable stack run.
  assert.equal(process.env.HT_DISPOSABLE_STACK, '1');
  const inApi = (...args) => execFileSync('docker', ['compose', 'exec', '-T', 'api', ...args], { encoding: 'utf8' });
  inApi('sh', '-c', 'test -z "$GMAIL_ADDRESS" && test -z "$GMAIL_APP_PASSWORD"');
  const browser = await launchBrowser();
  t.after(() => browser.close());
  const members = await browser.newContext();
  const staff = await browser.newContext();
  members.setDefaultTimeout(12000);
  staff.setDefaultTimeout(12000);
  const visitor = await members.newPage();
  const other = await members.newPage();
  const editor = await staff.newPage();
  const stale = await staff.newPage();
  const path = '/events/giza-plateau-walk';
  const read = async url => {
    const response = await members.request.get(api + '/api/v1' + url);
    assert.equal(response.status(), 200);
    return response.json();
  };
  const register = tab => tab.getByRole('button', { name: 'Register interest' });
  const withdraw = tab => tab.getByRole('button', { name: 'Withdraw interest' });
  const account = await members.request.post(api + '/api/v1/auth/register', { data: {
    name: 'Two tabs', occupation: 'Student', email: randomUUID() + '@example.test', password: randomUUID(),
  } });
  assert.equal(account.status(), 200);

  // Both tabs have the same initial state. Repeating the visible action must be harmless.
  for (const tab of [visitor, other]) {
    await tab.goto(web + path);
    await register(tab).waitFor();
  }
  for (const tab of [visitor, other]) {
    await register(tab).click();
    await withdraw(tab).waitFor();
    assert.deepEqual((await read('/account')).events.map(event => event.slug), ['giza-plateau-walk']);
  }
  for (const tab of [visitor, other]) {
    await withdraw(tab).click();
    await register(tab).waitFor();
    assert.equal((await read('/account')).events.length, 0);
  }

  await editor.goto(web + '/login');
  await editor.locator('[name=email]').fill('admin@heritagetrail.local');
  await editor.locator('[name=password]').fill(inApi('cat', '/data/keys/initial-admin-password').trim());
  await editor.locator('main button[type=submit]').click();
  await editor.waitForURL(web + '/admin');
  const field = (name, tab = editor) => tab.locator('[name="Input.' + name + '"]');
  const save = async (section, status, tab = editor) => {
    const result = tab.waitForResponse(r => r.request().method() === 'POST' && r.url() === api + '/admin/' + section);
    await tab.locator('.admin-form button[type=submit]').click();
    assert.equal((await result).status(), status);
    await tab.waitForLoadState('domcontentloaded');
  };

  // Use actual form submissions so only controls rendered after the rejection are posted again.
  const site = await read('/sites/petra');
  const edit = api + '/admin/sites/' + site.id + '/edit';
  for (const tab of [editor, stale]) await tab.goto(edit);
  await field('RemoveImages').first().check();
  await field('TimelineText').fill('1200 | Founded\n1460 - Rebuilt');
  await field('QuoteText').fill('Missing attribution');
  await save('sites', 200);
  assert.match(await editor.getByRole('alert').innerText(), /Timeline line 2/);
  await field('TimelineText').fill('1200 | Founded\n1460 | Rebuilt');
  await save('sites', 200);
  assert.match(await editor.getByRole('alert').innerText(), /quotation/);
  await field('QuoteText').fill('Example | Guide');
  await field('Lat').fill('91');
  await save('sites', 200);
  assert.ok(await field('RemoveImages').first().isChecked());
  assert.deepEqual(await read('/sites/petra'), site);
  await field('Lat').fill('30');
  await save('sites', 302);
  const edited = await read('/sites/petra');
  assert.deepEqual(edited.images, site.images.slice(1));
  assert.equal(edited.timeline[1].text, 'Rebuilt');
  assert.equal(edited.quote.source, 'Guide');

  // A stale tab should still contain its draft, with a link to the version that won.
  await field('Location', stale).fill('My unsaved draft');
  await save('sites', 409, stale);
  assert.equal(await field('Location', stale).inputValue(), 'My unsaved draft');
  await stale.getByRole('link', { name: 'Open latest version in a new tab' }).waitFor();
  assert.deepEqual(await read('/sites/petra'), edited);

  // A rejected date must preserve a poster removal. The open member page must learn the new date.
  const event = await read(path);
  await editor.goto(api + '/admin/events/' + event.id + '/edit');
  await editor.getByRole('checkbox', { name: 'Remove the current poster' }).check();
  await field('EndDate').fill('2001-01-01T10:00');
  await save('events', 200);
  assert.ok(await editor.getByRole('checkbox', { name: 'Remove the current poster' }).isChecked());
  assert.equal((await read(path)).posterUrl, event.posterUrl);
  await field('StartDate').fill('2001-01-01T09:00');
  await field('ItineraryText').fill('09:00 — Meet at the gate');
  await save('events', 302);
  assert.ok(!(await read(path)).posterUrl);
  await register(visitor).click();
  await visitor.getByRole('region', { name: 'Date, place and registration' }).locator('time', { hasText: '2001' }).waitFor();
  await register(visitor).waitFor({ state: 'detached' });
  assert.equal((await read('/account')).events.length, 0);
});
