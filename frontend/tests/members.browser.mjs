import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import domain from '../../shared/domain.json' with { type: 'json' };
import { launchBrowser, navigate } from './support/browser.mjs';

const origin = process.env.AUDIT_WEB_URL || 'http://127.0.0.1:3200';
const site = '/sites/machu-picchu';
const programme = '/events/sunrise-walk-machu-picchu';
let browser;
before(async () => {
  browser = await launchBrowser();
});
after(async () => browser?.close());

async function memberPage(t) {
  const page = await browser.newPage({ reducedMotion: 'reduce', serviceWorkers: 'block' });
  t.after(() => page.close());
  page.setDefaultTimeout(10000);
  // Each test supplies its own mutation responses. Never forward a write to the running site.
  await page.route('**/*', route => route.request().method() === 'GET' ? route.continue() : route.abort());
  return page;
}

async function openProgramme(page) {
  // A long-lived installation can have archived this walk. Pin the browser before its start.
  const response = await page.request.get(origin + '/backend/api/v1' + programme);
  assert.ok(response.ok());
  const event = await response.json();
  await page.clock.setFixedTime(new Date(Date.parse(event.registrationClosesAt) - 60000));
  await navigate(page, origin + programme);
}

test('an invitation keeps the recipient after failure and clears it after one confirmed retry', async t => {
  const page = await memberPage(t);
  const requests = [];
  const pending = Promise.withResolvers();
  t.after(() => pending.resolve());
  await page.route('**/api/v1/auth/me', route => route.fulfill({ json: { id: 'member' } }));
  await page.route('**/api/v1' + site + '/invite', async route => {
    requests.push(route.request().postDataJSON());
    if (requests.length === 1) return route.fulfill({ status: 503, json: { error: 'Mail unavailable' } });
    await pending.promise;
    await route.fulfill({ json: { ok: true, delivery: domain.mailDelivery.accepted } });
  });
  // The page only asks who the visitor is when there is a login cookie.
  await page.context().addCookies([{ name: domain.authCookieName, value: 'test', url: origin }]);
  await navigate(page, origin + site);
  const input = page.locator('#invite-email');
  const form = page.locator('form').filter({ has: input });
  const send = form.getByRole('button');
  const email = 'visitor@example.test';
  await input.fill('invalid');
  await send.click();
  await form.getByRole('alert').waitFor();
  assert.equal(await input.getAttribute('aria-invalid'), 'true');
  assert.equal(requests.length, 0);
  await input.fill(email);
  await send.click();
  await form.getByText('Mail unavailable').waitFor();
  assert.equal(await input.inputValue(), email);
  await send.click();
  await form.getByRole('button', { name: 'Sending…' }).waitFor();
  assert.ok(await send.isDisabled());
  assert.ok(!await input.isEditable());
  await form.evaluate(el => el.requestSubmit());
  pending.resolve();
  await form.getByRole('status').filter({ hasText: 'sent to ' + email }).waitFor();
  assert.match(requests[0].operationId, /^[0-9a-f-]{36}$/);
  assert.deepEqual(requests[0], requests[1]);
  assert.deepEqual(requests[0], { email, expectedMemberId: 'member', operationId: requests[0].operationId });
  assert.equal(await form.getByRole('alert').count(), 0);
  assert.equal(await input.inputValue(), '');
  await input.fill('other@example.test');
  assert.equal(await form.getByRole('status').count(), 0);
});

test('a recorded uncertain invitation requires a new explicit send and a fresh operation', async t => {
  const page = await memberPage(t);
  const ids = [];
  await page.route('**/api/v1/auth/me', route => route.fulfill({ json: { id: 'member' } }));
  await page.route('**/api/v1' + site + '/invite', route => {
    ids.push(route.request().postDataJSON().operationId);
    return route.fulfill({ status: 503, json: { delivery: domain.mailDelivery.unconfirmed, error: 'Delivery uncertain' } });
  });
  await page.context().addCookies([{ name: domain.authCookieName, value: 'test', url: origin }]);
  await navigate(page, origin + site);
  const input = page.locator('#invite-email');
  const form = page.locator('form').filter({ has: input });
  await input.fill('friend@example.test');
  for (let attempt = 1; attempt <= 2; attempt++) {
    await form.getByRole('button').click();
    await form.getByText('Delivery uncertain').waitFor();
    assert.equal(ids.length, attempt);
  }
  assert.notEqual(ids[0], ids[1]);
});

test('a lost registration response is checked with GET even when the change already took effect', async t => {
  const page = await memberPage(t);
  const calls = [];
  const pending = Promise.withResolvers();
  t.after(() => pending.resolve());
  await page.route('**/api/v1' + programme + '/interest', async route => {
    const method = route.request().method();
    calls.push(method);
    if (method === 'GET') return route.fulfill({ json: { interested: calls.includes('POST') } });
    await pending.promise;
    await route.abort('connectionreset');
  });
  await openProgramme(page);
  const save = page.getByRole('button', { name: 'Reserve a place' });
  await save.click();
  assert.ok(await save.isDisabled());
  await save.evaluate(button => button.click());
  pending.resolve();
  await page.getByRole('alert').filter({ hasText: 'Cannot reach the server' }).waitFor();
  await page.getByRole('button', { name: 'Check registration' }).click();
  await page.getByRole('button', { name: 'Cancel registration' }).waitFor();
  assert.deepEqual(calls, ['GET', 'POST', 'GET']);
  assert.equal(await page.locator('main [role=alert]').count(), 0);
});

test('an unavailable interest status must be read successfully before enabling a change', async t => {
  const page = await memberPage(t);
  const calls = [];
  await page.route('**/api/v1' + programme + '/interest', route => {
    calls.push(route.request().method());
    return route.fulfill(calls.length === 1
      ? { status: 503, json: { error: 'Unavailable' } }
      : { json: { interested: false } });
  });
  await openProgramme(page);
  await page.getByText('Could not check your registration.').waitFor();
  assert.equal(await page.getByRole('button', { name: 'Reserve a place' }).count(), 0);
  await page.getByRole('button', { name: 'Check registration' }).click();
  await page.getByRole('button', { name: 'Reserve a place' }).waitFor();
  assert.deepEqual(calls, ['GET', 'GET']);
});

test('an expired session asks for a new login, keeps the question and does not send it again', async t => {
  const page = await memberPage(t);
  const submissions = [];
  await page.route('**/api/v1/auth/me', route => route.fulfill({ json: { name: 'Test member', role: 'user' } }));
  await page.route(/\/api\/v1\/account(\?|$)/, route => route.fulfill({ json: {
    profile: { name: 'Test member', email: 'test@example.test', createdAt: '2026-02-10T12:00:00Z' },
    checkedInEventIds: [], events: [], changes: {}, coordinators: {}, fresh: [], seenAt: '2026-02-10T12:00:00Z', queries: [], invitations: [],
  } }));
  await page.route('**/api/v1/account/queries', route => {
    submissions.push(route.request().postDataJSON());
    return route.fulfill({ status: 401, json: { error: 'Session expired' } });
  });
  await navigate(page, origin + '/account');
  await page.getByRole('button', { name: 'Raise a query' }).click();
  await page.locator('#subject').fill('Walk');
  await page.locator('#message').fill('Where do we meet?');
  await page.getByRole('button', { name: 'Send query' }).click();
  await page.getByText('Log in again to review your question. Nothing was sent.').waitFor();
  assert.equal(await page.locator('#message').inputValue(), 'Where do we meet?');
  assert.ok(await page.locator('#message').isHidden());
  assert.match(submissions[0].operationId, /^[0-9a-f-]{36}$/);
  assert.deepEqual(submissions, [{ operationId: submissions[0].operationId, subject: 'Walk', message: 'Where do we meet?' }]);
});

test('registration keeps the destination and the entered occupation after a duplicate address', async t => {
  const page = await memberPage(t);
  const attempts = [];
  await page.route('**/api/v1/auth/register', route => {
    const body = route.request().postDataJSON();
    attempts.push(body);
    return route.fulfill(attempts.length === 1
      ? { status: 409, json: { error: 'Email already registered.' } }
      : { json: { id: 'm1', name: body.name, email: body.email, role: 'user' } });
  });
  await navigate(page, origin + '/register?next=' + encodeURIComponent(site));
  await page.locator('#name').fill(' Ava ');
  await page.locator('#email').fill('taken@example.test');
  await page.locator('#password').fill('Example-Only-123');
  const submit = page.locator('main button[type=submit]');
  await submit.click();
  await page.locator('#occupation[aria-invalid=true]:focus').waitFor();
  assert.equal(attempts.length, 0);
  await page.locator('#occupation').fill(' Archivist ');
  await submit.click();
  await page.getByRole('alert').filter({ hasText: 'Email already registered' }).waitFor();
  await page.locator('#email').fill('ava@example.test');
  await submit.click();
  await page.waitForURL(origin + site);
  assert.equal(attempts.length, 2);
  assert.deepEqual(attempts[1], { name: 'Ava', email: 'ava@example.test', password: 'Example-Only-123', occupation: 'Archivist' });
});

test('a rejected login stays on the form and a retry returns to the intended programme', async t => {
  const page = await memberPage(t);
  let calls = 0;
  await page.route('**/api/v1/auth/login', route => route.fulfill(++calls === 1
    ? { status: 401, json: { error: 'Incorrect password.' } }
    : { json: { id: 'm1', name: 'Ava', email: 'ava@example.test', role: 'user' } }));
  await navigate(page, origin + '/login?next=' + encodeURIComponent(programme));
  await page.locator('#email').fill('ava@example.test');
  await page.locator('#password').fill('incorrect');
  const submit = page.locator('main button[type=submit]');
  await submit.click();
  await page.getByRole('alert').filter({ hasText: 'Incorrect password' }).waitFor();
  assert.equal(await page.locator('#email').inputValue(), 'ava@example.test');
  await page.locator('#password').fill('Example-Only-123');
  await submit.click();
  await page.waitForURL(origin + programme);
  assert.equal(calls, 2);
});

test('contact keeps the message after an unconfirmed response and clears it after a successful retry', async t => {
  const page = await memberPage(t);
  const attempts = [];
  await page.route('**/api/v1/contact', route => {
    if (route.request().method() === 'GET') return route.continue();
    attempts.push(route.request().postDataJSON());
    return route.fulfill({ json: { ok: attempts.length === 2 } });
  });
  await navigate(page, origin + '/contact');
  await page.locator('#name').fill('Ava');
  await page.locator('#email').fill('ava@example.test');
  const message = page.locator('#message');
  await message.fill('When do you open?');
  const submit = page.locator('main button[type=submit]');
  await submit.click();
  await page.getByRole('alert').filter({ hasText: 'did not confirm' }).waitFor();
  assert.equal(await message.inputValue(), 'When do you open?');
  await submit.click();
  await page.getByRole('status').filter({ hasText: 'Message sent' }).waitFor();
  assert.equal(await message.inputValue(), '');
  assert.equal(attempts.length, 2);
  assert.deepEqual(attempts[0], attempts[1]);
});

test('account retries a failed read, keeps an unsaved question and refreshes once after confirmation', async t => {
  const page = await memberPage(t);
  let reads = 0, writes = 0;
  const question = { subject: 'Walk', message: 'Where do we meet?' };
  await page.route('**/api/v1/auth/me', route => route.fulfill({ json: { name: 'Ava', role: 'user' } }));
  await page.route(/\/api\/v1\/account(\?|$)/, route => {
    if (++reads === 1) return route.fulfill({ status: 503, json: { error: 'Account unavailable' } });
    const queries = writes === 2 ? [{ id: 'q1', ...question, status: 'Open', createdAt: new Date().toISOString() }] : [];
    return route.fulfill({ json: {
      profile: { name: 'Ava', email: 'ava@example.test', createdAt: '2026-02-10T12:00:00Z' },
      checkedInEventIds: [], events: [], changes: {}, coordinators: {}, fresh: [], seenAt: '2026-02-10T12:00:00Z', queries, invitations: [],
    } });
  });
  await page.route('**/api/v1/account/queries', route => route.fulfill({ json: { ok: ++writes === 2 } }));
  await navigate(page, origin + '/account');
  await page.getByRole('button', { name: 'Retry' }).click();
  await page.getByRole('button', { name: 'Raise a query' }).click();
  await page.locator('#subject').fill(question.subject);
  await page.locator('#message').fill(question.message);
  const send = page.getByRole('button', { name: 'Send query' });
  await send.click();
  await page.getByRole('alert').filter({ hasText: 'did not confirm' }).waitFor();
  assert.equal(await page.locator('#message').inputValue(), question.message);
  await send.click();
  await page.locator('main p').filter({ hasText: question.message }).waitFor();
  assert.equal(await page.locator('#message').inputValue(), '');
  assert.deepEqual([reads, writes], [3, 2]);
});
