import { test } from 'node:test';
import assert from 'node:assert/strict';
import { launchBrowser } from './support/browser.mjs';
import { signUp, signOut } from './member-actions.mjs';

test('a reader can ask for help without mail and keep or release a reserved place', async t => {
  assert.equal(process.env.HT_DISPOSABLE_STACK, '1');
  const web = process.env.AUDIT_WEB_URL;
  const browser = await launchBrowser();
  t.after(() => browser.close());
  const page = await browser.newPage({ viewport: { width: 1280, height: 720 } });
  page.setDefaultTimeout(15000);
  const button = name => page.getByRole('button', { name, exact: true });
  const login = async (email, password, path) => {
    await page.goto(web + '/login');
    await page.locator('#email').fill(email);
    await page.locator('#password').fill(password);
    await page.locator('main button[type=submit]').click();
    await page.waitForURL(web + path);
  };

  await page.goto(web + '/login');
  await page.getByRole('link', { name: 'Forgot your password?' }).click();
  await page.getByText(/No reset link can be sent/).waitFor();
  assert.equal(await page.locator('main input').count(), 0);
  await page.goto(web + '/contact');
  await page.getByText(/Email replies are off/).waitFor();
  await page.getByRole('link', { name: 'ask a question in your account' }).click();
  await page.waitForURL(url => url.pathname === '/login');
  const member = await signUp(page, web, { name: 'Linh Tran' });
  await page.goto(web + '/admin/queries');
  await page.waitForURL(web + '/account');

  await page.goto(web + '/events');
  await page.locator('main a[href="/events/temple-walk-angkor"]').first().click();
  await button('Reserve a place').click();
  await button('Cancel registration').click();
  const dialog = page.getByRole('dialog');
  await dialog.getByText(/Temple Walk/).waitFor();
  await button('Keep my place').click();
  await page.reload();
  await button('Cancel registration').waitFor();
  await page.goto(web + '/account');
  await page.getByText('Place reserved', { exact: true }).waitFor();
  await button('Raise a query').click();
  const subject = 'Angkor meeting point ' + member.email.slice(0, 6);
  await page.locator('#subject').fill(subject);
  await page.locator('#message').fill('Where should we meet before the walk?');
  await button('Send query').click();
  await page.getByText(subject, { exact: true }).waitFor();
  await signOut(page, web);

  await login('admin@heritagetrail.local', process.env.HT_ADMIN_PASSWORD, '/admin');
  await page.locator('nav a[href="/admin/queries"]').click();
  const query = page.locator('article').filter({ hasText: subject });
  const reply = 'Meet at the west causeway at 06:45.';
  await query.locator('[name=reply]').fill(reply);
  await query.locator('button[type=submit]').click();
  await page.getByRole('alert').filter({ hasText: 'email notification could not be sent' }).waitFor();
  await button('Log out').click();
  await page.waitForURL(url => !url.pathname.startsWith('/admin'));

  await login(member.email, member.password, '/account');
  await page.getByText(reply, { exact: false }).first().waitFor();
  await page.locator('main a[href="/events/temple-walk-angkor"]').first().click();
  await button('Cancel registration').click();
  await button('Confirm cancellation').click();
  await page.getByText('Your registration is cancelled.').waitFor();
  await page.reload();
  await button('Reserve a place').waitFor();
  await page.close();
});
