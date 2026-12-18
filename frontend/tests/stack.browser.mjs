import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { createHash, randomUUID } from 'node:crypto';
import credits from '../../shared/media-credits.json' with { type: 'json' };
import { test } from 'node:test';
import { chromium } from 'playwright';
import { contentContract } from './oracles/contracts.mjs';

const offset = Number(process.env.HT_TEST_PORT_OFFSET || 0);
const local = port => 'http://127.0.0.1:' + (port + offset);
const web = local(3200);
const api = local(5382);

test('fresh Compose stack connects members, admins, mail failure handling and S3', async t => {
  // This test writes fixtures. Run only against a disposable Compose project.
  assert.equal(process.env.HT_DISPOSABLE_STACK, '1', 'An isolated test stack is required');
  const inApi = (...args) => execFileSync('docker', ['compose', 'exec', '-T', 'api', ...args], { encoding: 'utf8' });
  inApi('sh', '-c', 'test -z "$GMAIL_ADDRESS" && test -z "$GMAIL_APP_PASSWORD"');
  const browser = await chromium.launch({ channel: 'chrome' });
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
  await visitor.getByRole('button', { name: 'Register interest' }).waitFor();
  await visitor.goto(web + '/account');
  await visitor.getByRole('heading', { name: 'Test member' }).waitFor();
  await visitor.locator('header a[href="/account"]').waitFor();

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
  await visitor.waitForURL(web + '/login?next=' + encodeURIComponent(site));
  await visitor.locator('#email').fill(id + '@example.test');
  await visitor.locator('#password').fill('Sample-' + id);
  await visitor.locator('main button[type=submit]').click();
  await visitor.waitForURL(web + site);
  await visitor.locator('header a[href="/account"]').waitFor();
  assert.equal(sends.length, 1);
  assert.equal((await sends[0].response()).status(), 401);

  await visitor.locator('#invite-email').fill(recipient);
  await invite.click();
  await visitor.getByRole('alert').filter({ hasText: 'Could not deliver' }).waitFor();
  assert.equal(sends.length, 2);
  assert.equal((await sends[1].response()).status(), 503);

  await visitor.locator('main a[href="' + programme + '"]').first().click();
  await visitor.getByRole('button', { name: 'Register interest' }).click();
  await visitor.getByRole('button', { name: 'Withdraw interest' }).click();
  await visitor.getByRole('button', { name: 'Register interest' }).waitFor();
  await visitor.reload();
  await visitor.getByRole('button', { name: 'Register interest' }).click();
  await visitor.getByRole('button', { name: 'Withdraw interest' }).waitFor();
  await visitor.goto(web + '/account');
  await visitor.locator('main a[href="' + programme + '"]').waitFor();
  await visitor.locator('.invitation-list li').filter({ hasText: recipient }).getByText(/Delivery failed/).waitFor();
  await visitor.locator('#subject').fill(id);
  await visitor.locator('#message').fill('Where does the walk begin?');
  await visitor.getByRole('button', { name: 'Send query' }).click();
  await visitor.getByText(id, { exact: true }).waitFor();

  await admin.goto(api + '/auth/login');
  await admin.locator('[name=email]').fill('admin@heritagetrail.local');
  const password = inApi('cat', '/data/keys/initial-admin-password').trim();
  await admin.locator('[name=password]').fill(password);
  await admin.locator('button[type=submit]').click();
  await admin.waitForURL(api + '/admin');
  await admin.goto(api + '/admin/queries');
  const query = admin.locator('article').filter({ hasText: id });
  await query.locator('[name=reply]').fill('At the visitor centre.');
  await query.locator('button[type=submit]').click();
  await admin.getByText('At the visitor centre.', { exact: false }).first().waitFor();
  await visitor.reload();
  await visitor.getByText('Reply: At the visitor centre.').waitFor();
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
  assert.equal(new URL(uploaded.imageUrl).origin, local(9200));
  assert.match(new URL(uploaded.imageUrl).pathname, /^\/heritagetrail\/[a-f0-9]{32}\.webp$/);
  await visitor.goto(web + '/gallery');
  const added = visitor.locator('figure').filter({ hasText: id });
  await added.waitFor();
  assert.equal(await added.locator('a').count(), 0);
  const image = await visitor.request.get(uploaded.imageUrl);
  assert.equal(image.status(), 200);
  assert.equal(image.headers()['content-type'], 'image/webp');

  admin.once('dialog', dialog => dialog.accept());
  const row = admin.locator('.gallery-item').filter({ hasText: id });
  await row.getByRole('button', { name: 'Remove' }).click();
  await admin.getByRole('status').filter({ hasText: 'Image removed' }).waitFor();
  assert.equal(await row.count(), 0);
  const removed = await visitor.request.get(uploaded.imageUrl);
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
