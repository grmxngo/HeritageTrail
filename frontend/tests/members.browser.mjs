import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { chromium } from 'playwright';
import domain from '../../shared/contracts/domain.json' with { type: 'json' };
import { navigate } from './oracles/browser.mjs';

const origin = process.env.AUDIT_WEB_URL || 'http://127.0.0.1:3200';
const site = '/sites/machu-picchu';
const programme = '/events/sunrise-walk-machu-picchu';
let browser;
before(async () => {
  browser = await chromium.launch(process.env.CHROME_PATH
    ? { executablePath: process.env.CHROME_PATH } : { channel: 'chrome' });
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
  await page.clock.setFixedTime(new Date(Date.parse(event.startDate) - 60000));
  await navigate(page, origin + programme);
}

test('an invitation keeps the recipient after failure and clears it after one confirmed retry', async t => {
  const page = await memberPage(t);
  const requests = [];
  const pending = Promise.withResolvers();
  t.after(() => pending.resolve());
  await page.route('**/api/v1' + site + '/invite', async route => {
    requests.push(route.request().postDataJSON());
    if (requests.length === 1) return route.fulfill({ status: 503, json: { error: 'Mail unavailable' } });
    await pending.promise;
    await route.fulfill({ json: { ok: true, delivery: domain.mailDelivery.accepted } });
  });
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
  await form.getByRole('status').filter({ hasText: 'accepted for sending to ' + email }).waitFor();
  assert.deepEqual(requests, [{ email }, { email }]);
  assert.equal(await form.getByRole('alert').count(), 0);
  assert.equal(await input.inputValue(), '');
  await input.fill('other@example.test');
  assert.equal(await form.getByRole('status').count(), 0);
});

test('a lost toggle response is checked with GET even when the change already took effect', async t => {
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
  const save = page.getByRole('button', { name: 'Register interest' });
  await save.click();
  assert.ok(await save.isDisabled());
  await save.evaluate(button => button.click());
  pending.resolve();
  await page.getByRole('alert').filter({ hasText: 'Cannot reach the server' }).waitFor();
  await page.getByRole('button', { name: 'Check saved interest' }).click();
  await page.getByRole('button', { name: 'Withdraw interest' }).waitFor();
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
  await page.getByText('Could not check your saved interest.').waitFor();
  assert.equal(await page.getByRole('button', { name: 'Register interest' }).count(), 0);
  await page.getByRole('button', { name: 'Check saved interest' }).click();
  await page.getByRole('button', { name: 'Register interest' }).waitFor();
  assert.deepEqual(calls, ['GET', 'GET']);
});

test('an expired session sends a member back to login without resubmitting a question', async t => {
  const page = await memberPage(t);
  const submissions = [];
  await page.route('**/api/v1/auth/me', route => route.fulfill({ json: { name: 'Test member', role: 'user' } }));
  await page.route('**/api/v1/account', route => route.fulfill({ json: { events: [], queries: [], invitations: [] } }));
  await page.route('**/api/v1/account/queries', route => {
    submissions.push(route.request().postDataJSON());
    return route.fulfill({ status: 401, json: { error: 'Session expired' } });
  });
  await navigate(page, origin + '/account');
  await page.locator('#subject').fill('Walk');
  await page.locator('#message').fill('Where do we meet?');
  await page.getByRole('button', { name: 'Send query' }).click();
  await page.waitForURL(origin + '/login');
  assert.deepEqual(submissions, [{ subject: 'Walk', message: 'Where do we meet?' }]);
});
