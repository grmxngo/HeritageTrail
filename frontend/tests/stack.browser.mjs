import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { test } from 'node:test';
import { chromium } from 'playwright';
import { contentContract } from './oracles/contracts.mjs';

const web = 'http://127.0.0.1:3200';
const api = 'http://127.0.0.1:5382';

test('fresh Compose stack connects members, admins, Mailpit and S3', async t => {
  // This test writes fixtures. Run only against a disposable Compose project.
  assert.equal(process.env.HT_DISPOSABLE_STACK, '1', 'An isolated test stack is required');
  const browser = await chromium.launch({ channel: 'chrome' });
  t.after(() => browser.close());
  const visitor = await browser.newPage();
  const admin = await browser.newPage();
  for (const page of [visitor, admin]) page.setDefaultTimeout(15000);
  const id = randomUUID();
  const recipient = 'friend-' + id + '@example.test';
  const details = await contentContract(api);
  assert.equal(details.status, 'PASS', JSON.stringify(details.evidence.issues));
  assert.equal(details.evidence.counts.sites, 18);
  assert.equal(details.evidence.counts.about, 6);

  await visitor.goto(web + '/register');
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
  await visitor.waitForURL(web + '/account');
  await visitor.getByRole('heading', { name: 'Test member' }).waitFor();
  await visitor.locator('header a[href="/account"]').waitFor();

  await visitor.goto(web + '/sites/machu-picchu');
  await visitor.locator('#invite-email').fill(recipient);
  await visitor.getByRole('button', { name: 'Send invitation' }).click();
  await visitor.getByRole('status').filter({ hasText: recipient }).waitFor();
  const mail = await visitor.request.get('http://127.0.0.1:8225/api/v1/messages');
  const message = (await mail.json()).messages.find(m => m.To.some(to => to.Address === recipient));
  assert.ok(message, 'Mailpit received the invitation');
  const delivered = await visitor.request.get('http://127.0.0.1:8225/api/v1/message/' + message.ID);
  assert.match(await delivered.text(), /sites\/machu-picchu/);

  const programme = '/events/sunrise-walk-machu-picchu';
  await visitor.locator('main a[href="' + programme + '"]').first().click();
  await visitor.getByRole('button', { name: 'Register interest' }).click();
  await visitor.getByRole('button', { name: 'Withdraw interest' }).waitFor();
  await visitor.goto(web + '/account');
  await visitor.locator('main a[href="' + programme + '"]').waitFor();
  await visitor.locator('#subject').fill(id);
  await visitor.locator('#message').fill('Where does the walk begin?');
  await visitor.getByRole('button', { name: 'Send query' }).click();
  await visitor.getByText(id, { exact: true }).waitFor();

  await admin.goto(api + '/auth/login');
  await admin.locator('[name=email]').fill('admin@heritagetrail.local');
  await admin.locator('[name=password]').fill('Admin123!');
  await admin.locator('button[type=submit]').click();
  await admin.waitForURL(api + '/admin');
  await admin.goto(api + '/admin/queries');
  const query = admin.locator('article').filter({ hasText: id });
  await query.locator('[name=reply]').fill('At the visitor centre.');
  await query.locator('button[type=submit]').click();
  await admin.getByText('At the visitor centre.', { exact: false }).first().waitFor();
  await visitor.reload();
  await visitor.getByText('Reply: At the visitor centre.').waitFor();

  await admin.goto(api + '/admin/about/what-we-do');
  await admin.locator('textarea[name="Page.Content"]').fill('Updated by the organisation ' + id);
  await admin.locator('.admin-form button[type=submit]').click();
  await admin.waitForURL(api + '/admin/about');
  await visitor.goto(web + '/about/what-we-do');
  await visitor.getByText('Updated by the organisation ' + id).waitFor();

  await admin.goto(api + '/admin/gallery');
  const photo = new URL('../../backend/src/HeritageTrail.Web/wwwroot/images/sites/petra/img0.jpg', import.meta.url);
  await admin.locator('#photo').setInputFiles(fileURLToPath(photo));
  await admin.locator('#caption').fill(id);
  await admin.getByRole('button', { name: 'Add image' }).click();
  await admin.getByText(id, { exact: true }).first().waitFor();
  const gallery = await visitor.request.get(api + '/api/v1/gallery');
  const uploaded = (await gallery.json()).find(item => item.caption === id);
  assert.ok(uploaded);
  assert.match(uploaded.imageUrl, /^http:\/\/127\.0\.0\.1:9200\/heritagetrail\/[a-f0-9]{32}\.webp$/);
  const image = await visitor.request.get(uploaded.imageUrl);
  assert.equal(image.status(), 200);
  assert.equal(image.headers()['content-type'], 'image/webp');
});
