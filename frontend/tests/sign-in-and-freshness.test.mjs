// The password pages, the calls behind the account page, and pages that must be read again after an edit.
import test, { afterEach, mock } from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import React from 'react';
import { renderElement, renderPage, route, visibleText } from './support/render.mjs';

const require = createRequire(import.meta.url);
const transport = mock.method(globalThis, 'fetch', () => assert.fail('Unexpected request'));
const api = require('../src/lib/api/index.ts');
afterEach(() => {
  transport.mock.mockImplementation(() => assert.fail('Unexpected request'));
  transport.mock.resetCalls();
});
const answer = data => transport.mock.mockImplementation(async () => Response.json(data));
const lastCall = () => {
  const [url, init] = transport.mock.calls.at(-1).arguments;
  return { path: new URL(url).pathname + new URL(url).search, init };
};

for (const [path, title, field] of [
  ['forgot-password/', 'Forgot your password?', 'email'],
  ['reset-password/', 'Choose a new password', 'password'],
]) {
  test(`${path} asks for one thing, stays out of search and cannot put it in the address`, async () => {
    const html = await renderPage(path);
    assert.match(visibleText(html), new RegExp(title.replace('?', '\\?')));
    const form = /<form[\s\S]*?<\/form>/.exec(html)[0];
    assert.match(form, /^<form[^>]* method="post"/);
    assert.deepEqual([...form.matchAll(/<input[^>]* name="([^"]+)"/g)].map(m => m[1]), [field]);
    // Until the page is ready, pressing Enter must not send the form the old way.
    assert.match(form, /<button[^>]*type="submit"[^>]*disabled/);
    assert.deepEqual(route(path).metadata.robots, { index: false, follow: false });
  });
}

test('the page behind the mailed link tells no other site its address', () => {
  assert.equal(route('reset-password/').metadata.referrer, 'no-referrer');
});

test('a password link counts as sent only when the server confirms it', async () => {
  answer({ ok: true });
  await api.requestPasswordLink('lan@example.test');
  assert.equal(lastCall().path, '/api/v1/auth/forgot-password');
  assert.deepEqual(JSON.parse(lastCall().init.body), { email: 'lan@example.test' });
  for (const damaged of [{}, { ok: 'yes' }, null]) {
    answer(damaged);
    await assert.rejects(api.requestPasswordLink('lan@example.test'), { status: 502 });
  }
});

test('a new password needs a confirmed session before the page moves on', async () => {
  const member = { id: 'm1', name: 'Lan', email: 'lan@example.test', role: 'user' };
  answer(member);
  assert.deepEqual(await api.resetPassword('c0de', 'New password 1'), member);
  assert.deepEqual(JSON.parse(lastCall().init.body), { code: 'c0de', password: 'New password 1' });
  for (const damaged of [{ ok: true }, { ...member, email: '' }, null]) {
    answer(damaged);
    await assert.rejects(api.resetPassword('c0de', 'New password 1'), { status: 502 });
  }
});

test('account changes name the account they were typed for and need a confirmation', async () => {
  const profile = { expectedEmail: 'lan@example.test', profileVersion: 3, name: 'Lan', occupation: 'Guide', phone: '', address: '', organization: '' };
  const password = { expectedEmail: 'lan@example.test', currentPassword: 'old one', newPassword: 'New password 1' };
  for (const [send, body, path] of [[api.updateProfile, profile, 'profile'], [api.changePassword, password, 'password']]) {
    answer({ ok: true });
    await send(body);
    assert.equal(lastCall().path, '/api/v1/account/' + path);
    assert.deepEqual(JSON.parse(lastCall().init.body), body);
    answer({ ok: false });
    await assert.rejects(send(body), { status: 502 });
  }
});

test('a profile photo is sent as a file, and removing it is an explicit choice', async () => {
  const profile = { email: 'lan@example.test', profileVersion: 4 };
  answer({ ok: true });
  const photo = new File([new Uint8Array([1, 2])], 'me.png', { type: 'image/png' });
  for (const [file, action] of [[photo, 'upload'], [null, 'remove']]) {
    await api.saveAvatar(profile, file);
    const { path, init } = lastCall();
    assert.equal(path, '/api/v1/account/avatar');
    assert.equal(init.body.get('actionType'), action);
    assert.equal(init.body.get('expectedEmail'), profile.email);
    assert.equal(init.body.get('profileVersion'), '4');
    assert.equal(init.body.has('photo'), file !== null);
    // The browser writes the type with its boundary. A type set by hand would make the file unreadable.
    assert.equal(init.headers['Content-Type'], undefined);
  }
});

test('the account asks again from the same moment, so new marks stay while the page is open', async () => {
  answer({});
  await api.fetchAccount();
  assert.equal(lastCall().path, '/api/v1/account');
  await api.fetchAccount('2026-12-25T10:00:00+07:00');
  assert.equal(lastCall().path, '/api/v1/account?since=2026-12-25T10%3A00%3A00%2B07%3A00');
});

test('sending the same text again is the same message, changed text is a new one', async () => {
  const { useSubmission } = require('../src/lib/useSubmission.ts');
  let keys;
  function Form() {
    const submission = useSubmission();
    const first = submission.key('Parking', 'Where?');
    const again = submission.key('Parking', 'Where?');
    const moved = submission.key('Parking W', 'here?');
    submission.complete();
    keys = [first, again, moved, submission.key('Parking W', 'here?')];
    return null;
  }
  await renderElement(React.createElement(Form));
  assert.equal(keys[0], keys[1]);
  assert.equal(new Set(keys).size, 3);
});

const team = { id: 'a', slug: 'our-team', title: 'Our team', content: 'First text', heroImage: null };
const office = { address: '1 First Street', email: 'office@example.test', phone: '', note: '' };
const photo = { id: 'g1', caption: 'First caption', imageUrl: '/images/sites/petra/img0.jpg' };
for (const [path, before, after, shown] of [
  ['about/', [team], [{ ...team, content: 'Second text' }], ['First text', 'Second text']],
  ['contact/', office, { ...office, address: '2 Second Street' }, ['1 First Street', '2 Second Street']],
  ['gallery/', [photo], [{ ...photo, caption: 'Second caption' }], ['First caption', 'Second caption']],
]) {
  test(`${path} shows an edit by staff at the next visit and asks no cache`, async () => {
    answer(before);
    assert.ok((await renderPage(path)).includes(shown[0]));
    answer(after);
    const html = await renderPage(path);
    assert.ok(html.includes(shown[1]));
    assert.ok(!html.includes(shown[0]));
    for (const call of transport.mock.calls) assert.equal(call.arguments[1].cache, 'no-store');
  });
}

test('no public page is frozen when the site is built', () => {
  for (const path of ['', 'sites/', 'explore/', 'events/', 'gallery/', 'about/', 'contact/', 'sites/[slug]/', 'events/[slug]/', 'about/[slug]/']) {
    assert.equal(route(path).dynamic, 'force-dynamic', path || 'home');
  }
});

test('a deleted programme gives a neutral title, and the office can be missing one detail', async () => {
  transport.mock.mockImplementation(async () => new Response(null, { status: 404 }));
  const { generateMetadata } = route('events/[slug]/');
  assert.deepEqual(await generateMetadata({ params: Promise.resolve({ slug: 'gone' }) }), { title: 'Programme' });
  answer({ ...office, phone: '+84 (234) 555-0142' });
  assert.match(await renderPage('contact/'), /href="tel:\+842345550142"/);
  answer(office);
  assert.doesNotMatch(await renderPage('contact/'), /href="tel:/);
});

test('an organisation without pages still leads to the contact form', async () => {
  answer([]);
  assert.match(await renderPage('about/'), /being updated[\s\S]*href="\/contact"/);
});
