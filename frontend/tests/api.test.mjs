import test, { after, afterEach, mock } from 'node:test';
import assert from 'node:assert/strict';

import domain from '../../shared/contracts/domain.json' with { type: 'json' };

// The client captures fetch when it loads. Supply a transport before importing it.
const unexpected = () => { throw new Error('Unexpected request'); };
const transport = mock.method(globalThis, 'fetch', unexpected);
const {
  fetchAllSites, inviteToSite, fetchInterest, setInterest, sendMemberQuery,
  registerUser, loginUser, logoutUser, sendContactMessage,
} = await import('../src/lib/api/index.ts');
afterEach(() => {
  transport.mock.mockImplementation(unexpected);
  transport.mock.resetCalls();
});
after(() => transport.mock.restore());

test('the directory keeps filters across 50-site pages and loads the final partial page', async () => {
  const calls = [];
  const respond = async url => {
    const { searchParams } = new URL(url);
    const page = Number(searchParams.get('page'));
    calls.push([page, searchParams.get('pageSize'), searchParams.get('category')]);
    const items = Array.from({ length: page === 3 ? 1 : 50 }, (_, i) => ({ id: (page - 1) * 50 + i }));
    return Response.json({ total: 101, page, pageSize: 50, items });
  };
  transport.mock.mockImplementation(respond);
  const result = await fetchAllSites('category=Temples&page=9');
  assert.deepEqual(calls, [1, 2, 3].map(page => [page, '50', 'Temples']));
  assert.deepEqual(result.items.map(item => item.id), Array.from({ length: 101 }, (_, i) => i));
});

test('an invitation must explicitly confirm mail acceptance', async () => {
  const email = 'friend@example.test';
  for (const payload of [{}, { ok: true, delivery: domain.mailDelivery.failed }, { ok: false, delivery: domain.mailDelivery.accepted }]) {
    transport.mock.mockImplementationOnce(() => Response.json(payload));
    await assert.rejects(inviteToSite('petra', email, 'member', 'operation'), { status: 502 });
  }
  const accepted = { ok: true, delivery: domain.mailDelivery.accepted };
  transport.mock.mockImplementationOnce(() => Response.json(accepted));
  assert.deepEqual(await inviteToSite('petra', email, 'member', 'operation'), accepted);
  const [url, options] = transport.mock.calls.at(-1).arguments;
  assert.equal(new URL(url).pathname, '/api/v1/sites/petra/invite');
  assert.deepEqual(JSON.parse(options.body), { email, expectedMemberId: 'member', operationId: 'operation' });
});

test('only a boolean can confirm interest after a read or a change', async () => {
  for (const action of [fetchInterest, slug => setInterest(slug, false, '2030-01-01T00:00:00Z', '2030-01-01T00:00:00Z')]) {
    transport.mock.mockImplementationOnce(() => Response.json({ interested: 'false' }));
    await assert.rejects(action('walk'), { status: 502 });
    transport.mock.mockImplementationOnce(() => Response.json({ interested: false }));
    assert.deepEqual(await action('walk'), { interested: false });
  }
  assert.deepEqual(transport.mock.calls.map(call => call.arguments[1].method ?? 'GET'), ['GET', 'GET', 'POST', 'POST']);
});

test('registration and withdrawal send the intended state and displayed time', async () => {
  const startDate = '2030-01-01T00:00:00Z';
  const registrationClosesAt = '2029-12-31T23:45:00Z';
  for (const interested of [true, false]) {
    transport.mock.mockImplementationOnce(() => Response.json({ interested }));
    await setInterest('walk', interested, startDate, registrationClosesAt, 12);
    assert.deepEqual(JSON.parse(transport.mock.calls.at(-1).arguments[1].body), { interested, startDate, registrationClosesAt, attendanceVersion: 12 });
  }
});

test('an expired session never retries a member action automatically', async () => {
  const actions = [
    () => inviteToSite('petra', 'friend@example.test', 'member'),
    () => setInterest('walk', true, '2030-01-01T00:00:00Z', '2030-01-01T00:00:00Z'),
    () => sendMemberQuery('Walk', 'Where do we meet?'),
  ];
  for (const action of actions) {
    transport.mock.mockImplementationOnce(() => new Response(null, { status: 401 }));
    await assert.rejects(action(), { status: 401 });
  }
  assert.equal(transport.mock.callCount(), actions.length);
});

test('registration and login need a confirmed account before leaving the form', async () => {
  const user = { id: 'member-1', name: 'Ava', email: 'ava@example.test', role: 'user' };
  const credentials = { email: user.email, password: 'example only' };
  const registration = { ...credentials, name: user.name, occupation: 'Student' };
  for (const [path, body, send] of [
    ['register', registration, () => registerUser(registration)],
    ['login', credentials, () => loginUser(credentials.email, credentials.password)],
  ]) {
    transport.mock.mockImplementationOnce(() => Response.json({ ok: true }));
    await assert.rejects(send(), { status: 502 });
    transport.mock.mockImplementationOnce(() => Response.json(user));
    assert.deepEqual(await send(), user);
    const [url, options] = transport.mock.calls.at(-1).arguments;
    assert.equal(new URL(url).pathname, '/api/v1/auth/' + path);
    assert.equal(options.method, 'POST');
    assert.deepEqual(JSON.parse(options.body), body);
  }
});

test('contact, member questions and logout reject an ambiguous success without replaying it', async () => {
  const actions = [
    () => sendContactMessage('Ava', 'ava@example.test', 'When do you open?'),
    () => sendMemberQuery('Walk', 'Where do we meet?'),
    logoutUser,
  ];
  for (const send of actions) {
    transport.mock.mockImplementationOnce(() => Response.json({ ok: false }));
    await assert.rejects(send(), { status: 502 });
    transport.mock.mockImplementationOnce(() => Response.json({ ok: true }));
    assert.deepEqual(await send(), { ok: true });
  }
  assert.equal(transport.mock.callCount(), actions.length * 2);
});
