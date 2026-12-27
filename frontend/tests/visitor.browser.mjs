import { signUp, signOut } from './member-actions.mjs';
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { randomUUID } from 'node:crypto';
import { launchBrowser } from './support/browser.mjs';

const offset = Number(process.env.HT_TEST_PORT_OFFSET || 0);
const web = 'http://127.0.0.1:' + (3200 + offset);
const mobile = { viewport: { width: 390, height: 844 }, reducedMotion: 'reduce' };
const site = '/sites/angkor-wat';
const destination = site + '#share';
const login = '/login?next=' + encodeURIComponent(destination);
let browser;
before(async () => {
  assert.equal(process.env.HT_DISPOSABLE_STACK, '1', 'Use a fresh disposable stack');
  browser = await launchBrowser();
});
after(async () => browser?.close());

async function open(t, path = '/') {
  const context = await browser.newContext(mobile);
  t.after(() => context.close());
  const page = await context.newPage();
  page.setDefaultTimeout(9000);
  await page.goto(web + path);
  return page;
}

const paths = locator => locator.evaluateAll(nodes => nodes.map(a => a.pathname.split('/').pop()).sort());
const results = page => page.locator('a.site-card[href^="/sites/"]');

test('private forms cannot leak fields to GET before JavaScript starts', async t => {
  const page = await browser.newPage({ javaScriptEnabled: false });
  t.after(() => page.close());
  for (const path of ['/login', '/register', '/contact']) {
    await page.goto(web + path);
    const form = page.locator('main form').first();
    assert.equal(await form.getAttribute('method'), 'post');
    assert.ok(await form.locator('button[type=submit]').isDisabled());
    const warning = page.locator('main noscript');
    assert.equal(await warning.textContent(), 'Enable JavaScript to use this form.');
    assert.ok(await warning.isVisible());
  }
});

test('country codes and native spellings agree on Home, Enter and filtered Back navigation', async t => {
  const page = await open(t);
  const uk = ['british-museum', 'stonehenge', 'tower-of-london'];
  const turkey = ['ephesus', 'hagia-sophia', 'topkapi-palace'];
  for (const [query, expected] of [
    ['UK', uk], ['England', uk], ['United Kingdom', uk], ['U.K.', uk], ['Turkey', turkey], ['Türkiye', turkey],
    ['Hue', ['hue-imperial-city']], ['Huế', ['hue-imperial-city']],
    ['Topkapi', ['topkapi-palace']], ['Schonbrunn', ['schonbrunn-palace']],
  ]) {
    await page.goto(web + '/');
    const input = page.locator('#home-search');
    await input.fill(query);
    await input.press('Enter');
    await page.waitForURL(url => url.pathname === '/sites' && url.searchParams.get('q') === query);
    await results(page).first().waitFor();
    assert.deepEqual(await paths(results(page)), expected, query);
  }
  await page.goto(web + '/sites?q=Turkey');
  const filter = page.getByRole('navigation', { name: 'Filter by category' });
  await filter.getByText('Palaces').click();
  await page.waitForURL(web + '/sites?q=Turkey&category=Palaces');
  await filter.getByText('Other heritage locations').click();
  // The filters are one choice, so this one takes the place of Palaces.
  const filtered = web + '/sites?q=Turkey&associated=true';
  await page.waitForURL(filtered);
  assert.deepEqual(await paths(results(page)), ['topkapi-palace']);
  await results(page).first().click();
  await page.waitForURL(web + '/sites/topkapi-palace');
  await page.goBack();
  await page.waitForURL(filtered);
  assert.equal(await page.getByRole('searchbox').inputValue(), 'Turkey');
  assert.deepEqual(await paths(results(page)), ['topkapi-palace']);
  await page.goto(web + '/sites?q=UK&q=Japan&page=99999999999999999999999999');
  assert.deepEqual(await paths(results(page)), uk);
});

async function focused(page, selector) {
  await page.waitForFunction(s => {
    const el = document.querySelector(s);
    if (!el || el !== document.activeElement) return false;
    const rect = el.getBoundingClientRect();
    return rect.top > 40 && rect.bottom < innerHeight;
  }, selector);
}
const credentials = () => ({ name: 'Guide reader', occupation: 'Student', email: randomUUID() + '@example.test', password: randomUUID() });
async function register(page) {
  const data = credentials();
  // Keep the original tab open with its draft, as when another tab changes accounts.
  const registration = await page.context().newPage();
  try {
    return await signUp(registration, web, data);
  } finally {
    await registration.close();
  }
}
async function loginAs(page, data) {
  await page.locator('#email').fill(data.email);
  await page.locator('#password').fill(data.password);
  await page.locator('main button[type=submit]').click();
}

test('mobile guest cancels, retries login and resumes the exact invitation without any automatic send', async t => {
  const page = await open(t);
  const data = await signUp(page, web, credentials());
  await signOut(page, web);
  const recipient = randomUUID() + '@example.test';
  const urls = [];
  page.on('request', req => urls.push(req.url()));
  await page.goto(web + site);
  const guest = page.getByRole('link', { name: 'Log in to invite a friend' });
  await guest.waitFor();
  assert.equal(await page.locator('#invite-email').count(), 0);
  await guest.click();
  await page.waitForURL(web + login);
  await page.getByRole('link', { name: 'Cancel' }).click();
  await page.waitForURL(web + destination);
  await focused(page, '#share a');
  await guest.click();
  await loginAs(page, { ...data, password: randomUUID() });
  await page.getByRole('alert').waitFor();
  await loginAs(page, data);
  await page.waitForURL(web + destination);
  await focused(page, '#invite-email');
  await page.locator('#invite-email').fill(recipient);
  assert.equal(await page.evaluate(email => [localStorage, sessionStorage].some(s => JSON.stringify(s).includes(email)), recipient), false);
  assert.ok(urls.every(url => !decodeURIComponent(url).includes(recipient) && !url.includes('/invite')));
});

test('a visitor who opens the site as localhost can register, and a foreign page still cannot', async t => {
  const local = web.replace('127.0.0.1', 'localhost');
  const path = '/register?next=' + encodeURIComponent(site);
  const page = await browser.newPage(mobile);
  t.after(() => page.close());
  await page.goto(local + path);
  assert.equal(page.url(), web + path);
  const data = credentials();
  await page.locator('#name').fill(data.name);
  await page.locator('#occupation').fill(data.occupation);
  await loginAs(page, data);
  await page.waitForURL(web + site);
  await page.context().clearCookies();
  await page.goto(local + login);
  assert.equal(page.url(), web + login);
  await loginAs(page, data);
  await page.waitForURL(web + destination);
  await page.goto(local + '/account');
  await page.getByRole('heading', { level: 1 }).waitFor();
  assert.equal(page.url(), web + '/account', 'the login holds under both names');
  for (const origin of [local, 'http://foreign.example']) {
    const refused = await fetch(web + '/backend/api/v1/auth/register', {
      method: 'POST', headers: { 'Content-Type': 'application/json', Origin: origin }, body: '{}',
    });
    assert.equal(refused.status, 403, origin);
  }
});

test('registration preserves the section and cancelling expired login discards the draft', async t => {
  const page = await open(t, site);
  await page.getByRole('link', { name: 'Log in to invite a friend' }).click();
  await page.locator('main a[href^="/register"]').click();
  await page.waitForURL(web + '/register?next=' + encodeURIComponent(destination));
  const data = credentials();
  await page.locator('#name').fill(data.name);
  await page.locator('#occupation').fill(data.occupation);
  await loginAs(page, data);
  await page.waitForURL(web + destination);
  await focused(page, '#invite-email');
  await page.locator('#invite-email').fill('discard@example.test');
  await page.context().clearCookies();
  await page.getByRole('button', { name: 'Send invitation' }).click();
  await page.getByRole('button', { name: 'Cancel and discard invitation' }).click();
  await focused(page, '#share a');
  await page.locator('#share a').click();
  await loginAs(page, data);
  await focused(page, '#invite-email');
  assert.equal(await page.locator('#invite-email').inputValue(), '');
});

test('failed session reads never expose a recipient field and can be retried', async t => {
  const page = await open(t);
  await register(page);
  await page.route('**/api/v1/auth/me', route => route.abort());
  await page.goto(web + destination);
  await page.getByText('Could not check your account.').waitFor();
  assert.equal(await page.locator('#invite-email').count(), 0);
  await page.unroute('**/api/v1/auth/me');
  await page.getByRole('button', { name: 'Try again' }).click();
  await page.locator('#invite-email').waitFor();
});

test('a second account in the same browser cannot send or inherit a stale invitation', async t => {
  const page = await open(t);
  await register(page);
  await page.goto(web + destination);
  await focused(page, '#invite-email');
  await page.locator('#invite-email').fill('private@example.test');
  await page.context().clearCookies();
  await register(page);
  const conflict = page.waitForResponse(r => r.url().endsWith('/invite'));
  await page.getByRole('button', { name: 'Send invitation' }).click();
  assert.equal((await conflict).status(), 409);
  await page.getByText(/previous invitation was discarded/).waitFor();
  assert.equal(await page.locator('#invite-email').inputValue(), '');
  const account = await page.request.get(web + '/backend/api/v1/account');
  assert.deepEqual((await account.json()).invitations, []);
});

test('an expired invitation is discarded if inline sign-in authenticates a different person', async t => {
  const page = await open(t);
  const other = await register(page);
  await page.context().clearCookies();
  await register(page);
  await page.goto(web + destination);
  await focused(page, '#invite-email');
  const calls = [];
  page.on('request', req => { if (req.url().endsWith('/invite')) calls.push(req); });
  await page.locator('#invite-email').fill('other-account@example.test');
  await page.context().clearCookies();
  await page.getByRole('button', { name: 'Send invitation' }).click();
  await loginAs(page, other);
  await page.getByText(/previous invitation was discarded/).waitFor();
  await focused(page, '#invite-email');
  assert.equal(await page.locator('#invite-email').inputValue(), '');
  assert.equal(calls.length, 1);
  assert.equal((await calls[0].response()).status(), 401);
});

test('a browser that blocks cookies is told so before an account is made', async t => {
  const page = await browser.newPage(mobile);
  t.after(() => page.close());
  await page.addInitScript(() => Object.defineProperty(document, 'cookie', { get: () => '', set: () => {} }));
  const sent = [];
  page.on('request', request => { if (request.method() === 'POST') sent.push(request.url()); });
  const data = credentials();
  await page.goto(web + '/register');
  await page.locator('#name').fill(data.name);
  await page.locator('#occupation').fill(data.occupation);
  await loginAs(page, data);
  await page.getByRole('alert').filter({ hasText: 'Your browser blocks cookies' }).waitFor();
  await page.goto(web + '/login');
  await loginAs(page, data);
  await page.getByRole('alert').filter({ hasText: 'Your browser blocks cookies' }).waitFor();
  assert.deepEqual(sent, []);
});

test('a duplicate email cannot take over an account and a corrected registration resumes the invitation', async t => {
  const page = await open(t);
  const original = await signUp(page, web, credentials());
  await signOut(page, web);
  await page.goto(web + site);
  await page.getByRole('link', { name: 'Log in to invite a friend' }).click();
  await page.locator('main a[href^="/register"]').click();
  const next = { ...credentials(), name: 'Museum Archivist', occupation: 'Archivist' };
  await page.locator('#name').fill(next.name);
  await page.locator('#occupation').fill(next.occupation);
  await loginAs(page, { ...next, email: original.email.toUpperCase() });
  await page.getByRole('alert').filter({ hasText: 'Email already registered' }).waitFor();
  assert.equal(await page.locator('#occupation').inputValue(), next.occupation);
  assert.equal(await page.locator('#name').inputValue(), next.name);
  await loginAs(page, next);
  await page.waitForURL(web + destination);
  await focused(page, '#invite-email');
  await signOut(page, web);
  await page.goto(web + '/login');
  await loginAs(page, original);
  await page.waitForURL(web + '/account');
  await page.getByRole('heading', { name: original.name, exact: true }).waitFor();
});
