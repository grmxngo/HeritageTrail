import { readFileSync } from 'node:fs';
import { signUp, signOut } from './member-actions.mjs';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { files } from './media-files.mjs';
import { test } from 'node:test';
import { launchBrowser } from './support/browser.mjs';
import { contentContract } from './support/catalogue.mjs';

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
  await signUp(page, web, { name: 'Test member' });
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
  assert.deepEqual(details.issues, []);
  assert.equal(details.sites, 32);
  assert.equal(details.about, 6);

  const programme = '/events/sunrise-walk-machu-picchu';
  await visitor.goto(web + programme);
  await visitor.getByRole('button', { name: 'Reserve a place' }).click();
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
  // Confirm the current programme after signing in. The original guest click cannot reserve a place.
  await visitor.getByRole('button', { name: 'Reserve a place' }).click();
  await visitor.getByRole('button', { name: 'Cancel registration' }).waitFor();
  await visitor.getByRole('status').filter({ hasText: 'Your place is reserved.' }).waitFor();
  await visitor.goto(web + '/account');
  await visitor.getByText('Place reserved', { exact: true }).waitFor();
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
  await visitor.getByRole('button', { name: 'Cancel registration' }).click();
  await visitor.getByRole('button', { name: 'Confirm cancellation' }).click();
  await visitor.getByRole('button', { name: 'Reserve a place' }).waitFor();
  await visitor.reload();
  await visitor.getByRole('button', { name: 'Reserve a place' }).click();
  await visitor.getByRole('button', { name: 'Cancel registration' }).waitFor();
  await visitor.getByRole('status').filter({ hasText: 'Your place is reserved.' }).waitFor();
  await visitor.goto(web + '/account');
  await visitor.getByText('Place reserved', { exact: true }).waitFor();
  await visitor.locator('main a[href="' + programme + '"]').waitFor();
  await visitor.locator('.invitation-list li').filter({ hasText: recipient }).getByText(/Could not be sent/).waitFor();
  await visitor.getByRole('button', { name: 'Raise a query' }).click();
  await visitor.locator('#subject').fill(id);
  await visitor.locator('#message').fill('Where does the walk begin?');
  await visitor.getByRole('button', { name: 'Send query' }).click();
  await visitor.getByText(id, { exact: true }).waitFor();

  await admin.goto(web + '/login');
  await admin.locator('[name=email]').fill('admin@heritagetrail.local');
  const password = process.env.HT_ADMIN_PASSWORD;
  await admin.locator('[name=password]').fill(password);
  await admin.locator('main button[type=submit]').click();
  await admin.waitForURL(web + '/admin');
  await admin.locator('nav a[href="/admin/queries"]').click();
  const query = admin.locator('article').filter({ hasText: id });
  await query.locator('[name=reply]').fill('At the visitor centre.');
  await query.locator('button[type=submit]').click();
  await admin.getByText('At the visitor centre.', { exact: false }).first().waitFor();
  // A new login must retrieve the saved reply even when the email was refused.
  await signOut(visitor, web);
  await visitor.goto(web + '/login');
  await visitor.locator('#email').fill(id + '@example.test');
  await visitor.locator('#password').fill('Sample-' + id);
  await visitor.locator('main button[type=submit]').click();
  await visitor.waitForURL(web + '/account');
  await visitor.getByText('At the visitor centre.').waitFor();
  await visitor.reload();
  await visitor.getByText('At the visitor centre.').waitFor();
  await admin.getByRole('alert').filter({ hasText: 'email notification could not be sent' }).waitFor();

  const other = await browser.newPage();
  await other.goto(web + '/contact');
  await other.getByText(/Email replies are off/).waitFor();
  await other.locator('#name').fill('Visitor');
  await other.locator('#email').fill('contact-' + id + '@example.test');
  await other.locator('#message').fill('A general enquiry ' + id);
  await other.locator('main form button[type=submit]').click();
  await other.getByText(/Message sent/).waitFor();
  await admin.locator('nav a[href="/admin/contact"]').click();
  const contact = admin.getByRole('row').filter({ hasText: 'A general enquiry ' + id });
  await contact.getByRole('link', { name: 'Reply' }).click();
  const draft = 'Please meet us at the visitor centre.';
  await admin.locator('#response').fill(draft);
  await admin.getByText(/Email is disabled. Save a draft/).waitFor();
  const send = admin.getByRole('button', { name: 'Save draft' });
  await send.click();
  await admin.locator('dialog[open]').waitFor();
  await admin.keyboard.press('Escape');
  assert.equal(await admin.locator('#response').inputValue(), draft);
  await send.click();
  await admin.locator('dialog[open] button[value=yes]').click();
  await admin.getByText(/Draft saved. No email was sent/).waitFor();
  await admin.reload();
  await contact.getByRole('link', { name: 'Reply' }).click();
  assert.equal(await admin.locator('#response').inputValue(), draft);
  await admin.getByRole('link', { name: 'Back to contact messages' }).click();
  await contact.getByRole('button', { name: /as handled/ }).click();
  await admin.locator('.flash-toast').waitFor();
  await contact.getByText('Handled', { exact: true }).waitFor();
  await admin.reload();
  await contact.getByRole('button', { name: /as waiting/ }).click();
  await contact.getByRole('button', { name: /as handled/ }).waitFor();
  await other.goto(web + '/register?next=' + encodeURIComponent(site));
  await other.locator('main a[href^="/login"]').click();
  await other.waitForURL(web + '/login?next=' + encodeURIComponent(site));
  const second = { name: 'Another member', email: randomUUID() + '@example.test',
    password: 'Member-' + id, occupation: 'Student' };
  await signUp(other, web, second);
  await signOut(other, web);
  await other.goto(web + '/login?next=' + encodeURIComponent(site));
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
  // A renamed text file must fail, and the editor must be able to retry without losing the caption.
  await admin.locator('#caption').fill(id);
  await admin.locator('#photo').setInputFiles({ name: 'broken.jpg', mimeType: 'image/jpeg', buffer: Buffer.from('not an image') });
  await admin.getByRole('button', { name: 'Add image' }).click();
  await admin.getByText('The file content does not match its image extension.').first().waitFor();
  assert.equal(await admin.locator('#caption').inputValue(), id);
  await admin.locator('#photo').setInputFiles({ name: 'petra.jpg', mimeType: 'image/jpeg', buffer: await photo.body() });
  await admin.getByRole('button', { name: 'Add image' }).click();
  await admin.getByText(id, { exact: true }).first().waitFor();
  const gallery = await visitor.request.get(api + '/api/v1/gallery');
  const uploaded = (await gallery.json()).find(item => item.caption === id);
  assert.ok(uploaded);
  assert.match(uploaded.imageUrl, /^\/images\/uploads\/[a-f0-9]{32}\.webp$/);
  const object = local(9200) + '/heritagetrail/' + uploaded.imageUrl.split('/').at(-1);
  await visitor.goto(web + '/gallery');
  const added = visitor.locator('figure').filter({ hasText: id });
  await added.scrollIntoViewIfNeeded();
  await added.locator('img').evaluate(img => img.decode());
  assert.ok(await added.locator('img').isVisible());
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

test('the installed catalogue serves every bundled file and supports video seeking', async () => {
  const bucket = local(9200) + '/heritagetrail';
  assert.equal((await fetch(bucket)).status, 403, 'Bucket listing must stay private');
  assert.ok(files.length);
  const photo = api + files[0];
  const head = await fetch(photo, { method: 'HEAD' });
  assert.equal(head.status, 200);
  assert.match(head.headers.get('cache-control'), /max-age=86400/);
  const tag = head.headers.get('etag');
  assert.ok(tag);
  assert.equal((await fetch(photo, { headers: { 'If-None-Match': tag } })).status, 304);
  for (const path of files) {
    const response = await fetch(api + path);
    assert.equal(response.status, 200, path);
    const mime = path.endsWith('.jpg') ? 'image/jpeg' : path.endsWith('.webm') ? 'video/webm' : 'image/webp';
    assert.equal(response.headers.get('content-type'), mime, path);
    const bytes = Buffer.from(await response.arrayBuffer());
    assert.deepEqual(bytes, readFileSync(new URL('../../docker/media' + path, import.meta.url)), path);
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
  const register = tab => tab.getByRole('button', { name: 'Reserve a place' });
  const withdraw = tab => tab.getByRole('button', { name: 'Cancel registration' });
  await signUp(visitor, web, { name: 'Two tabs' });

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
    await tab.getByRole('button', { name: 'Confirm cancellation' }).click();
    await register(tab).waitFor();
    assert.equal((await read('/account')).events.length, 0);
  }

  await editor.goto(web + '/login');
  await editor.locator('[name=email]').fill('admin@heritagetrail.local');
  await editor.locator('[name=password]').fill(process.env.HT_ADMIN_PASSWORD);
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
  // An open tab polls every eight seconds. The stale submission itself is covered in publishing.browser.mjs.
  await visitor.bringToFront();
  await visitor.getByRole('region', { name: 'Date, place and registration' }).locator('time', { hasText: '2001' }).waitFor({ timeout: 20000 });
  await register(visitor).waitFor({ state: 'detached' });
  assert.equal((await read('/account')).events.length, 0);
});

test('mobile recovery with mail disabled keeps the address private and rejects a bad link', async t => {
  assert.equal(process.env.HT_DISPOSABLE_STACK, '1');
  execFileSync('docker', ['compose', 'exec', '-T', 'api', 'sh', '-c',
    'test -z "$GMAIL_ADDRESS" && test -z "$GMAIL_APP_PASSWORD"']);
  const browser = await launchBrowser();
  t.after(() => browser.close());
  const mobile = { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true };
  const member = await browser.newPage(mobile);
  const email = randomUUID() + '@example.test';
  await member.goto(web + '/register?next=%2Fsites%2Fpetra');
  await member.locator('#name').fill('Demo visitor');
  await member.locator('#occupation').fill('Student');
  await member.locator('#email').fill(email);
  await member.locator('#password').fill(randomUUID());
  await member.locator('main form button[type=submit]').tap();
  await member.waitForURL(web + '/sites/petra');
  await member.getByRole('button', { name: 'Account menu' }).tap();
  await member.getByRole('button', { name: 'Log out' }).tap();
  await member.waitForURL(web + '/');
  await member.close();

  // Start signed out in a separate browser context. Do not intercept requests.
  const page = await browser.newPage(mobile);
  page.setDefaultTimeout(10000);
  const alert = page.getByRole('alert').filter({ hasText: /\S/ }).first();
  async function submit(path, status) {
    const response = page.waitForResponse(r => r.url().endsWith(path) && r.request().method() === 'POST');
    await page.locator('main form button[type=submit]').tap();
    assert.equal((await response).status(), status);
    await alert.waitFor();
    return alert.innerText();
  }
  await page.goto(web + '/login');
  await page.locator('main a[href="/forgot-password"]').tap();
  await page.getByText(/Email is disabled. No reset link/).waitFor();
  assert.equal(await page.locator('#email').count(), 0);
  // Even a stale form receives the same refusal for known and unknown addresses.
  const answers = [];
  for (const address of [email, randomUUID() + '@example.test']) {
    const res = await page.request.post(web + '/backend/api/v1/auth/forgot-password', {
      headers: { Origin: web }, data: { email: address },
    });
    assert.equal(res.status(), 503);
    answers.push((await res.json()).error);
  }
  assert.match(answers[0], /No reset link/);
  assert.equal(answers[0], answers[1]);
  await page.goto(web + '/reset-password#' + randomUUID().replaceAll('-', '').repeat(2));
  await page.waitForFunction(() => location.hash === '');
  await page.locator('#password').fill(randomUUID());
  assert.match(await submit('/auth/reset-password', 400), /expired or was already used/);
  await alert.getByRole('link').tap();
  await page.waitForURL(web + '/forgot-password');
});

test('locking a signed-in member blocks access and unlocking preserves their saved programme', async t => {
  assert.equal(process.env.HT_DISPOSABLE_STACK, '1');
  const browser = await launchBrowser();
  t.after(() => browser.close());
  const member = await browser.newPage();
  const admin = await browser.newPage();
  for (const page of [member, admin]) page.setDefaultTimeout(12000);
  const user = await signUp(member, web, { name: 'River Walker' });
  await member.goto(web + '/events');
  await member.locator('a[href="/events/petra-by-night"]').first().click();
  await member.getByRole('button', { name: 'Reserve a place' }).click();
  await member.getByRole('button', { name: 'Cancel registration' }).waitFor();
  await member.goto(web + '/account');
  await member.getByText('Place reserved', { exact: true }).waitFor();

  const login = async (page, email, password) => {
    await page.goto(web + '/login');
    await page.locator('#email').fill(email);
    await page.locator('#password').fill(password);
    await page.locator('main form button[type=submit]').click();
  };
  const password = process.env.HT_ADMIN_PASSWORD;
  await login(admin, 'admin@heritagetrail.local', password);
  await admin.locator('nav a[href="/admin/members"]').click();
  await admin.locator('#member-search').fill(user.email);
  await admin.getByRole('button', { name: 'Search', exact: true }).click();
  await admin.getByRole('link', { name: user.name }).click();
  const lock = admin.getByRole('button', { name: 'Lock account', exact: true });
  await lock.waitFor();
  const noScript = await browser.newContext({ javaScriptEnabled: false, storageState: await admin.context().storageState() });
  const safe = await noScript.newPage();
  await safe.goto(admin.url());
  await safe.getByText(/Actions that need confirmation are disabled/).waitFor();
  for (const name of ['Lock account', 'Make coordinator']) {
    assert.equal(await safe.getByRole('button', { name, exact: true }).isDisabled(), true);
  }
  await noScript.close();
  await lock.click();
  await admin.locator('#reason:invalid').waitFor();
  const reason = 'Membership under review';
  await admin.locator('#reason').fill(reason);
  await lock.click();
  await admin.locator('dialog[open] button[value=yes]').click();
  const unlock = admin.getByRole('button', { name: 'Unlock account' });
  await unlock.waitFor();
  await admin.reload();
  await unlock.waitFor();
  await member.reload();
  await member.waitForURL(url => url.pathname === '/login');
  assert.equal(await member.getByText('Place reserved', { exact: true }).count(), 0);
  await login(member, user.email, user.password);
  await member.getByRole('alert').filter({ hasText: reason }).waitFor();
  await unlock.click();
  await lock.waitFor();
  await login(member, user.email, user.password);
  await member.waitForURL(web + '/account');
  await member.getByText('Place reserved', { exact: true }).waitFor();
});

test('member changes details and password, invalidating a second session and the old password', async t => {
  assert.equal(process.env.HT_DISPOSABLE_STACK, '1');
  const browser = await launchBrowser();
  t.after(() => browser.close());
  const member = await browser.newPage();
  const second = await browser.newPage();
  for (const page of [member, second]) page.setDefaultTimeout(12000);
  const user = await signUp(member, web, { name: 'Lan Mai' });
  const login = async password => {
    await second.goto(web + '/login');
    await second.locator('#email').fill(user.email);
    await second.locator('#password').fill(password);
    await second.locator('main form button[type=submit]').click();
  };
  await login(user.password);
  await second.waitForURL(web + '/account');
  await second.getByRole('heading', { name: user.name }).waitFor();
  const click = name => member.getByRole('button', { name, exact: true }).click();
  const dialog = member.locator('dialog[open]');
  await click('Edit details');
  await dialog.locator('[name=name]').fill('Lan Pham');
  await click('Save changes');
  await member.getByRole('heading', { name: 'Lan Pham' }).waitFor();
  await second.reload();
  await second.getByRole('heading', { name: 'Lan Pham' }).waitFor();
  await click('Change password');
  const password = randomUUID();
  const current = dialog.locator('[name=currentPassword]');
  await current.fill(randomUUID());
  await dialog.locator('[name=newPassword]').fill(password);
  await click('Save password');
  await dialog.getByRole('alert').filter({ hasText: 'current password is incorrect' }).waitFor();
  await current.fill(user.password);
  await click('Save password');
  await member.getByRole('status').filter({ hasText: 'Your other devices are logged out.' }).waitFor();
  await member.reload();
  await member.getByRole('heading', { name: 'Lan Pham' }).waitFor();
  await second.reload();
  await second.waitForURL(url => url.pathname === '/login');
  await login(user.password);
  await second.getByRole('alert').waitFor();
  await login(password);
  await second.waitForURL(web + '/account');
  await second.getByRole('heading', { name: 'Lan Pham' }).waitFor();
});

test('mobile member edits contact fields, cancels an edit and clears optional data visible to staff', async t => {
  assert.equal(process.env.HT_DISPOSABLE_STACK, '1');
  const browser = await launchBrowser();
  t.after(() => browser.close());
  const page = await browser.newPage({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true });
  const admin = await browser.newPage();
  for (const tab of [page, admin]) tab.setDefaultTimeout(12000);
  const original = await signUp(page, web);
  const tap = name => page.getByRole('button', { name, exact: true }).tap();
  const form = page.getByRole('dialog');
  const input = name => form.locator('[name="' + name + '"]');
  const fields = { name: 'Nguyễn Mai Lan', occupation: 'Archivist', organization: 'Hanoi Museum',
    phone: '+84 900 000 000', address: 'Đường thử nghiệm, Hà Nội' };
  await tap('Edit details');
  await input('name').fill('Discard this name');
  await tap('Cancel');
  await tap('Edit details');
  assert.equal(await input('name').inputValue(), original.name);
  assert.equal(await form.locator('input[type=email], [name=role]').count(), 0);
  await input('occupation').fill(' ');
  await tap('Save changes');
  await form.getByText('Occupation is required.').waitFor();
  for (const [key, value] of Object.entries(fields)) await input(key).fill(value);
  await tap('Save changes');
  await page.getByText('Your details are saved.').waitFor();
  await page.reload();
  await page.getByRole("main").getByText(original.email, { exact: true }).waitFor();
  await tap('Edit details');
  for (const [key, value] of Object.entries(fields)) assert.equal(await input(key).inputValue(), value);
  const secret = process.env.HT_ADMIN_PASSWORD;
  await admin.goto(web + '/login');
  await admin.locator('#email').fill('admin@heritagetrail.local');
  await admin.locator('#password').fill(secret);
  await admin.locator('main button[type=submit]').click();
  await admin.locator('nav a[href="/admin/members"]').click();
  await admin.locator('#member-search').fill(original.email);
  await admin.getByRole('button', { name: 'Search', exact: true }).click();
  await admin.getByRole('link', { name: fields.name }).click();
  const profile = admin.locator('section[aria-labelledby=profile]');
  await profile.getByText(original.email, { exact: true }).waitFor();
  const optional = ['phone', 'address', 'organization'];
  for (const key of optional) {
    await profile.getByText(fields[key], { exact: true }).waitFor();
    await input(key).fill('');
  }
  await tap('Save changes');
  await page.getByText('Your details are saved.').waitFor();
  await admin.reload();
  await profile.getByText(fields.occupation, { exact: true }).waitFor();
  for (const key of optional) assert.equal(await profile.getByText(fields[key], { exact: true }).count(), 0);
});

test('an email change never claims success when the outgoing server is disabled', async t => {
  assert.equal(process.env.HT_DISPOSABLE_STACK, '1');
  execFileSync('docker', ['compose', 'exec', '-T', 'api', 'sh', '-c',
    'test -z "$GMAIL_ADDRESS" && test -z "$GMAIL_APP_PASSWORD"']);
  const browser = await launchBrowser();
  t.after(() => browser.close());
  const page = await browser.newPage({ viewport: { width: 360, height: 800 } });
  page.setDefaultTimeout(12000);
  const user = await signUp(page, web);
  const click = name => page.getByRole('button', { name, exact: true }).click();
  await click('Verify email');
  await click('Send verification code');
  await page.getByText(/verification is unavailable/).waitFor();
  await page.locator('#verification-code').fill('12345678');
  await click('Confirm email');
  await page.getByText(/Invalid or expired code/).waitFor();
  await page.keyboard.press('Escape');
  await page.reload();
  await page.getByRole('button', { name: 'Verify email' }).waitFor();
  await click('Change email');
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('New email', { exact: true }).fill(user.email.toUpperCase());
  await dialog.getByLabel('Current password').fill(user.password);
  await click('Send codes');
  await dialog.getByText(/different from your current email/).waitFor();
  await dialog.getByLabel('New email', { exact: true }).fill(randomUUID() + '@example.test');
  await click('Send codes');
  await dialog.getByText(/could not send both codes/).waitFor();
  await click('I have codes');
  await dialog.locator('#currentCode').fill('12345678');
  await dialog.locator('#newCode').fill('12345678');
  await click('Confirm change');
  await dialog.getByText(/Invalid or expired codes/).waitFor();
  await click('Cancel change');
  await page.reload();
  await page.getByRole('main').getByText(user.email, { exact: true }).waitFor();
});

test('a staff member can retry the same page after the API comes back', async t => {
  const project = process.env.COMPOSE_PROJECT_NAME;
  assert.equal(process.env.HT_DISPOSABLE_STACK, '1');
  assert.match(project ?? '', /^hte2e[a-f0-9]{32}$/, 'Use run-roles.mjs with a new test project');
  const compose = (...args) => execFileSync('docker', ['compose', '-p', project, ...args]);
  const browser = await launchBrowser();
  t.after(() => browser.close());
  const page = await browser.newPage();
  await page.goto(web + '/login');
  await page.locator('#email').fill(process.env.HT_ADMIN_EMAIL);
  await page.locator('#password').fill(process.env.HT_ADMIN_PASSWORD);
  await page.locator('main button[type=submit]').click();
  await page.waitForURL(web + '/admin');
  try {
    compose('stop', 'api');
    const down = await page.goto(web + '/admin/gallery');
    assert.equal(down.status(), 503);
    assert.match(down.headers()['cache-control'], /no-store/);
    await page.getByRole('heading', { name: 'We couldn’t load this page' }).waitFor();
    const data = await page.request.get(web + '/backend/healthz');
    assert.ok(data.status() >= 500);
    assert.doesNotMatch(await data.text(), /Try again/);
  } finally {
    compose('up', '-d', '--no-build', '--no-deps', '--wait', 'api');
  }
  await page.getByRole('button', { name: 'Try again' }).click();
  await page.getByRole('heading', { name: 'Gallery', exact: true }).waitFor();
  assert.equal(page.url(), web + '/admin/gallery');
});
