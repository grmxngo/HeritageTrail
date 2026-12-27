// The forgot-password and reset forms, and which answers a browser may keep. Read-only: every write is answered here.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { launchBrowser, navigate } from './support/browser.mjs';

const origin = process.env.AUDIT_WEB_URL || 'http://127.0.0.1:3200';
const code = 'a1'.repeat(32);
let browser;
before(async () => { browser = await launchBrowser(); });
after(async () => browser?.close());

async function guest(t, path, answers) {
  const page = await browser.newPage({ reducedMotion: 'reduce', serviceWorkers: 'block' });
  t.after(() => page.close());
  page.setDefaultTimeout(10000);
  const sent = [];
  await page.route('**/*', route => {
    const request = route.request();
    if (new URL(request.url()).pathname.endsWith('/api/v1/contact')) return route.fulfill({ json: { mailConfigured: true } });
    if (request.method() === 'GET') return route.continue();
    if (!new URL(request.url()).pathname.endsWith(path)) return route.abort();
    sent.push(request.postDataJSON());
    return route.fulfill(answers[sent.length - 1]);
  });
  return { page, sent, submit: () => page.locator('main form button[type=submit]').click() };
}

test('forgot password keeps the address after a failure and never says who is a member', async t => {
  const { page, sent, submit } = await guest(t, '/auth/forgot-password', [
    { status: 503, json: { error: 'We cannot send mail at the moment.' } }, { json: { ok: true } },
  ]);
  await navigate(page, origin + '/login');
  await page.locator('main a[href="/forgot-password"]').click();
  await page.waitForURL(origin + '/forgot-password');
  await submit();
  await page.locator('#forgot-email-error').waitFor();
  await page.locator('#email').fill('not-an-address');
  await submit();
  assert.equal(await page.locator('#email').getAttribute('aria-invalid'), 'true');
  assert.equal(sent.length, 0);
  await page.locator('#email').fill(' lan@example.test ');
  assert.equal(await page.locator('#forgot-email-error').count(), 0);
  await submit();
  await page.getByRole('alert').filter({ hasText: 'cannot send mail' }).waitFor();
  assert.match(await page.locator('#email').inputValue(), /lan@example\.test/);
  await submit();
  const answer = page.getByRole('status').filter({ hasText: 'Check your mail' });
  await answer.waitFor();
  assert.match(await answer.innerText(), /If lan@example\.test belongs to a member/);
  assert.deepEqual(sent, [{ email: 'lan@example.test' }, { email: 'lan@example.test' }]);
  await answer.getByRole('button', { name: 'try again' }).click();
  await page.locator('#email').waitFor();
});

test('the mailed code leaves the address bar, survives a used link and reaches only the server', async t => {
  const { page, sent, submit } = await guest(t, '/auth/reset-password', [
    { status: 400, json: { error: 'This link has expired or was already used.' } },
    { json: { id: 'm1', name: 'Lan', email: 'lan@example.test', role: 'user' } },
  ]);
  const asked = [];
  page.on('request', request => asked.push(request.url(), request.headers().referer ?? ''));
  await navigate(page, origin + '/reset-password#' + code);
  await page.waitForFunction(() => location.hash === '');
  await page.locator('#password').fill('short');
  await submit();
  await page.locator('#reset-password-error').waitFor();
  assert.equal(sent.length, 0);
  await page.locator('#password').fill('A new password 1');
  await submit();
  const alert = page.getByRole('alert').filter({ hasText: 'already used' });
  await alert.waitFor();
  assert.equal(await alert.locator('a').getAttribute('href'), '/forgot-password');
  await submit();
  await page.waitForURL(url => url.pathname !== '/reset-password');
  assert.deepEqual(sent, Array(2).fill({ code, password: 'A new password 1' }));
  assert.ok(asked.every(text => !text.includes(code)));
});

test('a link that lost its code explains itself instead of showing a form', async t => {
  const { page } = await guest(t, '/auth/reset-password', []);
  await navigate(page, origin + '/reset-password');
  await page.getByRole('heading', { name: 'This link is not complete' }).waitFor();
  assert.equal(await page.locator('main form').count(), 0);
});

for (const path of ['/', '/sites', '/explore', '/events', '/gallery', '/about', '/contact', '/sites/petra', '/events/petra-by-night', '/about/what-we-do']) {
  test(`${path} is asked for again on every visit`, async () => {
    const response = await fetch(origin + path);
    await response.arrayBuffer();
    assert.equal(response.status, 200);
    assert.match(response.headers.get('cache-control'), /no-store|no-cache/);
  });
}

test('built files are kept for a year, because every build gives them new names', async () => {
  const html = await (await fetch(origin + '/')).text();
  const files = [...new Set(html.match(/\/_next\/static\/[^"\\]+\.(?:js|css)/g))];
  assert.ok(files.length > 3);
  for (const file of files) {
    const response = await fetch(origin + file);
    await response.arrayBuffer();
    assert.equal(response.status, 200, file);
    assert.match(response.headers.get('cache-control'), /max-age=31536000, immutable/, file);
  }
});

test('personal answers and staff pages keep their no-store on the way through the website', async () => {
  for (const [path, status] of [['/backend/api/v1/auth/me', 401], ['/backend/api/v1/events/petra-by-night/interest', 200]]) {
    const response = await fetch(origin + path);
    await response.arrayBuffer();
    assert.equal(response.status, status);
    assert.match(response.headers.get('cache-control'), /no-store/, path);
  }
  const staff = await fetch(origin + '/admin/members', { redirect: 'manual' });
  assert.ok([302, 307].includes(staff.status));
  assert.doesNotMatch(staff.headers.get('cache-control') ?? '', /max-age=[1-9]|public/);
});
