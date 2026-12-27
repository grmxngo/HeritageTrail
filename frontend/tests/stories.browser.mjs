import { disposable } from './support/disposable.mjs';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { test } from 'node:test';
import { launchBrowser } from './support/browser.mjs';

const { web } = disposable();

test('staff publish a site feature, reject stale edits and remove public access', async t => {
  const browser = await launchBrowser();
  t.after(() => browser.close());
  const desk = await browser.newContext();
  const [admin, guest, narrow] = await Promise.all([desk.newPage(), browser.newPage(), browser.newPage()]);
  for (const page of [admin, guest, narrow]) page.setDefaultTimeout(8000);
  const button = (page, name) => page.getByRole('button', { name, exact: true });
  const login = async (page, email, password, path) => {
    await page.goto(web + '/login');
    await page.locator('#email').fill(email);
    await page.locator('#password').fill(password);
    await page.locator('main button[type=submit]').click();
    await page.waitForURL(web + path);
  };

  const secret = process.env.HT_ADMIN_PASSWORD;
  await login(admin, 'admin@heritagetrail.local', secret, '/admin');

  const title = 'Carved stone ' + randomUUID().slice(0, 8);
  await admin.getByRole('link', { name: 'Stories', exact: true }).click();
  await admin.getByRole('link', { name: 'Write a story' }).click();
  await admin.locator('#title').fill(title);
  await admin.locator('#siteId').selectOption({ label: 'Angkor Wat' });
  await admin.locator('#intro').fill('Look at the figures on the wall.');
  await admin.locator('#body').fill('Follow the carved stone from left to right.');
  await button(admin, 'Save draft').click();
  await admin.getByText('Story saved. Draft.').waitFor();
  const id = admin.url().split('/').pop();
  const path = '/stories/' + id;
  const stale = await admin.context().newPage();
  await stale.goto(admin.url());
  await stale.locator('#body').fill('Concurrent text');
  assert.equal((await guest.request.get(web + '/backend/api/v1' + path)).status(), 404);
  await button(admin, 'Publish').click();
  await admin.getByText('Story saved. Published.').waitFor();
  await button(stale, 'Save draft').click();
  await stale.getByText(/changed in another tab/).waitFor({ timeout: 8000 });
  assert.equal(await stale.locator('#body').inputValue(), 'Concurrent text');
  await guest.goto(web + '/');
  await guest.getByRole('link', { name: 'Stories', exact: true }).first().click();
  await guest.getByRole('link', { name: new RegExp(title) }).click();
  await guest.getByText(/Follow the carved stone/).waitFor();
  await guest.getByRole('link', { name: /Explore Angkor Wat/ }).click();
  await guest.getByRole('link', { name: new RegExp(title) }).click();
  await guest.waitForURL(web + path);
  await narrow.setViewportSize({width: 360, height: 740});
  await narrow.goto(web + path);
  assert.ok(await narrow.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  await narrow.keyboard.press('Tab');
  await narrow.getByRole('link', { name: /All stories/ }).focus();
  await narrow.keyboard.press('Enter');
  await narrow.waitForURL(web + '/stories');
  assert.ok((await (await guest.request.get(web + '/sitemap.xml')).text()).includes(path));
  await button(admin, 'Unpublish').click();
  await admin.getByText('Story saved. Draft.').waitFor();
  assert.equal((await guest.request.get(web + '/backend/api/v1' + path)).status(), 404);
  assert.ok(!(await (await guest.request.get(web + '/sitemap.xml')).text()).includes(path));
  await guest.goto(web + '/stories');
  assert.equal(await guest.getByText(title, { exact: true }).count(), 0);
});
