import test from 'node:test';
import assert from 'node:assert/strict';
import { createApiClient, ApiError, isUnauthorized } from '../src/lib/api/http.ts';


test('successful requests preserve cookies, no-store and payload', async () => {
  const request = createApiClient('/backend/', async (url, init) => {
    assert.equal(url, '/backend/api/v1/sites');
    assert.equal(init.credentials, 'include');
    assert.equal(init.cache, 'no-store');
    return Response.json({ items: [{ name: 'Angkor Wat' }] });
  });
  assert.deepEqual(await request('/api/v1/sites'), { items: [{ name: 'Angkor Wat' }] });
});
test('401 stays distinguishable regardless of the API error wording', async () => {
  const request = createApiClient('', async () => Response.json({ error: 'Sign in required.' }, { status: 401 }));
  await assert.rejects(request('/account'), error => isUnauthorized(error) && error.message === 'Sign in required.');
});
test('server failure never masquerades as an expired session', async () => {
  const request = createApiClient('', async () => Response.json({ error: 'Unavailable' }, { status: 503 }));
  await assert.rejects(request('/account'), error => error.status === 503 && !isUnauthorized(error));
});
test('only a throttle passes a bounded retry delay to the error page, with no automatic replay', async () => {
  for (const [status, header, digest] of [
    [429, '23', 'HT_LIMIT_23'], [429, '0', 'HT_LIMIT_60'],
    [429, 'not a number', 'HT_LIMIT_60'], [500, '12', undefined],
  ]) {
    let calls = 0;
    const request = createApiClient('', async () => {
      calls++;
      return Response.json({ error: 'Rejected' }, { status, headers: { 'Retry-After': header } });
    });
    await assert.rejects(request('/contact', { method: 'POST' }), error =>
      error.status === status && error.digest === digest);
    assert.equal(calls, 1);
  }
});
test('non-JSON errors retain their HTTP status', async () => {
  const request = createApiClient('', async () => new Response('<html>gateway error</html>', { status: 502 }));
  await assert.rejects(request('/sites'), error => error instanceof ApiError && error.status === 502);
});
test('malformed success payload is a visible error', async () => {
  const request = createApiClient('', async () => new Response('not-json'));
  await assert.rejects(request('/sites'), error => error.status === 502);
});
test('204 succeeds without attempting to parse JSON', async () => {
  const request = createApiClient('', async () => new Response(null, { status: 204 }));
  assert.equal(await request('/logout'), undefined);
});
test('network failures are recoverable transport errors', async () => {
  const request = createApiClient('', async () => { throw new TypeError('network'); });
  await assert.rejects(request('/sites'), error => error.status === 0 && !isUnauthorized(error));
});
test('caller cancellation propagates without changing its meaning', async () => {
  const controller = new AbortController(); controller.abort();
  const aborted = new DOMException('Aborted', 'AbortError');
  const request = createApiClient('', async (_url, init) => { assert.equal(init.signal, controller.signal); throw aborted; });
  await assert.rejects(request('/sites', { signal: controller.signal }), error => error === aborted);
});
