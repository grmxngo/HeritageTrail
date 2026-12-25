// The account page as a member uses it: details, password, photo, questions, logging out and the login running out.
// Every answer that depends on a member, and every write, is given here, except in the one test marked below.
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { after, before, test } from 'node:test';
import domain from '../../shared/contracts/domain.json' with { type: 'json' };
import { launchBrowser, navigate } from './oracles/browser.mjs';

const origin = process.env.AUDIT_WEB_URL || 'http://127.0.0.1:3200';
const pixel = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');
let browser;
before(async () => { browser = await launchBrowser(); });
after(async () => browser?.close());

// answers: what each write gets, in order, by the end of its address.
async function member(t, answers = {}, change = {}) {
  const page = await browser.newPage({ reducedMotion: 'reduce', serviceWorkers: 'block' });
  t.after(() => page.close());
  page.setDefaultTimeout(10000);
  const profile = {
    id: 'm1', name: 'Ava', email: 'ava@example.test', createdAt: '2026-02-10T12:00:00Z', hasAvatar: false,
    profileVersion: 3, occupation: 'Teacher', organization: null, phone: null, address: null, ...change,
  };
  const state = { profile, sent: [], reads: 0, signedIn: true };
  await page.route('**/*', route => {
    const request = route.request(), path = new URL(request.url()).pathname;
    if (request.method() === 'GET') {
      if (path.endsWith('/api/v1/auth/me')) return route.fulfill({ json: { ...profile, role: 'user' } });
      if (!path.endsWith('/api/v1/account')) return route.continue();
      state.reads++;
      if (!state.signedIn) return route.fulfill({ status: 401, json: { error: 'Please log in.' } });
      return route.fulfill({ json: {
        profile, checkedInEventIds: [], events: [], changes: {}, coordinators: {}, fresh: [],
        seenAt: '2026-02-10T12:00:00Z', queries: [], invitations: [],
      } });
    }
    const name = path.split('/').pop();
    state.sent.push([name, name === 'avatar' ? request.postData() ?? '' : request.postDataJSON()]);
    const answer = answers[name]?.shift();
    return answer ? route.fulfill(answer) : route.abort();
  });
  await page.context().addCookies([{ name: domain.authCookieName, value: 'test', url: origin }]);
  await navigate(page, origin + '/account');
  const button = name => page.getByRole('button', { name, exact: true });
  await button('Edit details').waitFor();
  return { page, state, button, dialog: page.locator('dialog[open]') };
}

test('details: empty required fields are refused together and nothing is sent', async t => {
  const { page, state, button, dialog } = await member(t);
  await button('Edit details').click();
  await dialog.locator('[name=name]').fill('   ');
  await dialog.locator('[name=occupation]').fill('');
  await button('Save changes').click();
  await dialog.getByText('Name is required.').waitFor();
  await dialog.getByText('Occupation is required.').waitFor();
  assert.equal(await page.evaluate(() => document.activeElement.name), 'name');
  assert.deepEqual(state.sent, []);
});

test('details: a clash keeps what was typed, and the retry still names the version the member saw', async t => {
  const { page, state, button, dialog } = await member(t, { profile: [
    { status: 409, json: { error: 'Your details were changed elsewhere.' } }, { json: { ok: true } },
  ] });
  await button('Edit details').click();
  await dialog.locator('[name=name]').fill('  Ava Stone ');
  await dialog.locator('[name=phone]').fill('0123');
  await button('Save changes').click();
  await dialog.getByRole('alert').filter({ hasText: 'changed elsewhere' }).waitFor();
  assert.equal(await dialog.locator('[name=phone]').inputValue(), '0123');
  // The page reads the account again in the background: the form must not adopt the newer version silently.
  state.profile.profileVersion = 4;
  const reads = state.reads;
  await page.evaluate(() => document.dispatchEvent(new Event('visibilitychange')));
  for (let i = 0; i < 100 && state.reads === reads; i++) await page.waitForTimeout(50);
  assert.ok(state.reads > reads);
  await button('Save changes').click();
  await page.getByRole('status').filter({ hasText: 'Your details are saved.' }).waitFor();
  assert.equal(await dialog.count(), 0);
  assert.deepEqual(state.sent.map(([, body]) => [body.name, body.phone, body.profileVersion, body.expectedEmail]),
    Array(2).fill(['Ava Stone', '0123', 3, 'ava@example.test']));
});

test('password: a short or unchanged one is refused before sending, a wrong current one after', async t => {
  const { page, state, button, dialog } = await member(t, { password: [
    { status: 400, json: { error: 'The current password is wrong.' } }, { json: { ok: true } },
  ] });
  await button('Change password').click();
  const now = dialog.locator('[name=currentPassword]'), next = dialog.locator('[name=newPassword]');
  await now.fill('old-password');
  await next.fill('short');
  await button('Save password').click();
  await dialog.getByText('Password must be at least 8 characters.').waitFor();
  await next.fill('old-password');
  await button('Save password').click();
  await dialog.getByText('Choose a different password.').waitFor();
  assert.deepEqual(state.sent, []);
  await next.fill('new-password');
  await button('Save password').click();
  await dialog.getByRole('alert').filter({ hasText: 'current password is wrong' }).waitFor();
  await button('Save password').click();
  await page.getByRole('status').filter({ hasText: 'Your other devices are logged out.' }).waitFor();
  assert.equal(state.sent.length, 2);
  await button('Change password').click();
  assert.equal(await now.inputValue() + await next.inputValue(), '', 'A password must not stay in the form');
});

test('photo: a wrong type, an empty file, one over 5 MB and a broken image cannot be saved', async t => {
  const { state, button, dialog } = await member(t);
  await button('Change profile photo').click();
  const input = dialog.locator('#avatar');
  for (const [name, mimeType, buffer, message] of [
    ['notes.txt', 'text/plain', Buffer.from('hello'), 'up to 5 MB.'],
    ['empty.png', 'image/png', Buffer.alloc(0), 'up to 5 MB.'],
    ['large.png', 'image/png', Buffer.alloc(5 * 1024 * 1024 + 1), 'up to 5 MB.'],
    ['broken.png', 'image/png', Buffer.from('not an image'), 'not a readable image'],
  ]) {
    await input.setInputFiles({ name, mimeType, buffer });
    await dialog.getByRole('alert').filter({ hasText: message }).waitFor();
    assert.ok(await button('Save photo').isDisabled(), name);
  }
  assert.deepEqual(state.sent, []);
});

test('photo: a good one shows a preview, is sent once and survives a failed first try', async t => {
  const { page, state, button, dialog } = await member(t, { avatar: [
    { status: 503, json: { error: 'Photo storage is unavailable.' } }, { json: { ok: true } },
  ] });
  await button('Change profile photo').click();
  await dialog.locator('#avatar').setInputFiles({ name: 'me.png', mimeType: 'image/png', buffer: pixel });
  await dialog.getByRole('img', { name: 'Profile photo preview' }).waitFor();
  await button('Save photo').click();
  await dialog.getByRole('alert').filter({ hasText: 'storage is unavailable' }).waitFor();
  await button('Save photo').click();
  await page.getByRole('status').filter({ hasText: 'Profile photo updated.' }).waitFor();
  assert.equal(state.sent.length, 2);
  assert.ok(state.sent.every(([, body]) => body.includes('upload') && body.includes('ava@example.test')));
});

test('photo: removing asks first and sends no file', async t => {
  const { page, state, button, dialog } = await member(t, { avatar: [{ json: { ok: true } }] }, { hasAvatar: true });
  await button('Change profile photo').click();
  await button('Remove photo').click();
  await dialog.getByText('show initials instead?').waitFor();
  assert.deepEqual(state.sent, []);
  await button('Confirm removal').click();
  await page.getByRole('status').filter({ hasText: 'Profile photo removed.' }).waitFor();
  assert.ok(state.sent[0][1].includes('remove') && !state.sent[0][1].includes('filename'));
});

test('a window stays open while it is saving, and Escape closes it when idle', async t => {
  const { page, button, dialog } = await member(t);
  const pending = Promise.withResolvers();
  t.after(() => pending.resolve());
  await page.route('**/account/profile', async route => {
    await pending.promise;
    await route.fulfill({ status: 503, json: { error: 'Try later.' } });
  });
  await button('Edit details').click();
  await button('Save changes').click();
  await button('Saving…').waitFor();
  await page.keyboard.press('Escape');
  await button('Close').click();
  assert.equal(await dialog.count(), 1);
  pending.resolve();
  await dialog.getByRole('alert').filter({ hasText: 'Try later.' }).waitFor();
  await page.keyboard.press('Escape');
  await dialog.waitFor({ state: 'detached' });
  assert.ok(await button('Edit details').evaluate(el => el === document.activeElement), 'Focus returns to the button');
});

test('the login runs out while the page is open: the next read leads to the login page', async t => {
  const { page, state } = await member(t);
  state.signedIn = false;
  await page.context().clearCookies();
  await page.evaluate(() => document.dispatchEvent(new Event('visibilitychange')));
  await page.waitForURL('**/login**');
});

for (const [who, id, kept] of [['the same member', 'm1', 'Where do we meet?'], ['somebody else', 'm2', '']])
  test('a question written when the login ran out, after a login by ' + who, async t => {
    const { page, state, button, dialog } = await member(t, {
      queries: [{ status: 401, json: { error: 'Please log in.' } }],
      login: [{ json: { id, name: 'X', email: 'x@example.test', role: 'user' } }],
    });
    await button('Raise a query').click();
    await dialog.locator('#subject').fill('Walk');
    await dialog.locator('#message').fill('Where do we meet?');
    await button('Send query').click();
    await dialog.locator('[type=email]').fill('x@example.test');
    await dialog.locator('[type=password]').fill('some-password');
    await dialog.locator('form:visible button[type=submit]').click();
    await dialog.locator('#message').waitFor();
    assert.equal(await dialog.locator('#message').inputValue(), kept);
    assert.deepEqual(state.sent.map(([name]) => name), ['queries', 'login']);
  });

// The header asks the server who is logged in, so this one needs a real member: only on a throwaway stack.
test('the account menu closes on Escape and outside, and a failed logout says so and can be retried', {
  skip: process.env.HT_DISPOSABLE_STACK !== '1' && 'Registers a member: needs a throwaway stack',
}, async t => {
  const page = await browser.newPage({ reducedMotion: 'reduce', serviceWorkers: 'block' });
  t.after(() => page.close());
  page.setDefaultTimeout(10000);
  const registered = await page.request.post(origin + '/backend/api/v1/auth/register', {
    headers: { origin },
    data: { name: 'Menu member', email: randomUUID() + '@example.test', password: randomUUID(), occupation: 'Student' },
  });
  assert.ok(registered.ok());
  let tries = 0;
  await page.route('**/api/v1/auth/logout', route =>
    ++tries === 1 ? route.fulfill({ status: 503, json: { error: 'Unavailable' } }) : route.continue());
  await navigate(page, origin + '/account');
  const trigger = page.getByRole('button', { name: 'Account menu', exact: true });
  const menu = page.locator('#member-menu');
  await trigger.click();
  await page.keyboard.press('Escape');
  await menu.waitFor({ state: 'hidden' });
  assert.ok(await trigger.evaluate(el => el === document.activeElement));
  await trigger.click();
  await page.getByRole('heading', { name: 'Programmes' }).click();
  await menu.waitFor({ state: 'hidden' });
  await trigger.click();
  await menu.getByRole('button', { name: 'Log out' }).click();
  await menu.getByRole('alert').filter({ hasText: 'Could not log out.' }).waitFor();
  await menu.getByRole('button', { name: 'Log out' }).click();
  await page.waitForURL(origin + '/');
  await trigger.waitFor({ state: 'detached' });
  assert.equal((await page.request.get(origin + '/backend/api/v1/account')).status(), 401);
});

// A guest pressed Register interest, logged in and came back. minutes: how long that took.
async function returning(t, minutes, slug) {
  const programme = '/events/sunrise-walk-machu-picchu';
  const page = await browser.newPage({ reducedMotion: 'reduce', serviceWorkers: 'block' });
  t.after(() => page.close());
  page.setDefaultTimeout(10000);
  const event = await (await page.request.get(origin + '/backend/api/v1' + programme)).json();
  await page.clock.setFixedTime(new Date(Date.parse(event.registrationClosesAt) - 60000));
  const state = { sent: [], signedIn: false };
  await page.route('**/*', route => {
    const request = route.request(), get = request.method() === 'GET';
    if (!new URL(request.url()).pathname.endsWith(programme + '/interest')) return get ? route.continue() : route.abort();
    if (get) return route.fulfill({ json: { interested: state.signedIn && state.sent.length > 1 } });
    state.sent.push(request.method());
    return state.signedIn
      ? route.fulfill({ json: { ok: true, interested: true } })
      : route.fulfill({ status: 401, json: { error: 'Please log in.' } });
  });
  await navigate(page, origin + programme);
  await page.getByRole('button', { name: 'Register interest' }).click();
  await page.waitForURL('**/login**');
  assert.ok(decodeURIComponent(page.url()).includes(programme), 'The login page knows the way back');
  await page.evaluate(([age, other]) => {
    const key = 'ht-register-interest', press = JSON.parse(sessionStorage.getItem(key));
    sessionStorage.setItem(key, JSON.stringify({ slug: other ?? press.slug, at: press.at - age * 60000 }));
  }, [minutes, slug]);
  return { page, state, back: () => navigate(page, origin + programme) };
}

test('programmes: a press made before the login is carried out once after it', async t => {
  const { page, state, back } = await returning(t, 1);
  state.signedIn = true;
  await back();
  await page.getByRole('button', { name: 'Withdraw interest' }).waitFor();
  await back();
  await page.getByRole('button', { name: 'Withdraw interest' }).waitFor();
  assert.equal(state.sent.length, 2, 'One refused before the login, one accepted after it');
});

for (const [why, minutes, slug] of [['is older than half an hour', 31], ['belongs to another programme', 1, 'another-walk']])
  test('programmes: a press that ' + why + ' registers nobody', async t => {
    const { page, state, back } = await returning(t, minutes, slug);
    state.signedIn = true;
    await back();
    await page.getByRole('button', { name: 'Register interest' }).waitFor();
    await page.waitForTimeout(500);
    assert.equal(state.sent.length, 1);
  });

test('programmes: coming back without logging in does not send the visitor round in circles', async t => {
  const { page, state, back } = await returning(t, 1);
  await back();
  await page.getByRole('button', { name: 'Register interest' }).waitFor();
  await page.waitForTimeout(1000);
  assert.ok(page.url().endsWith('/events/sunrise-walk-machu-picchu'), page.url());
  assert.equal(state.sent.length, 2);
});

test('programmes: going offline warns that the schedule may be old, and coming back clears it', async t => {
  const page = await browser.newPage({ reducedMotion: 'reduce', serviceWorkers: 'block' });
  t.after(() => page.close());
  await navigate(page, origin + '/events');
  const warning = page.getByRole('status').filter({ hasText: 'offline' });
  await page.context().setOffline(true);
  await warning.waitFor({ timeout: 10000 });
  await page.context().setOffline(false);
  await warning.waitFor({ state: 'detached', timeout: 10000 });
});
