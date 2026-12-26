// Run alone on an idle disposable Compose stack. This test fills both real windows.
import assert from 'node:assert/strict';
import { setTimeout as delay } from 'node:timers/promises';
import test from 'node:test';

const offset = Number(process.env.HT_TEST_PORT_OFFSET);
const web = 'http://127.0.0.1:' + (3200 + offset);
const api = web + '/backend/api/v1';

async function concurrent(count, workers, send) {
  let next = 0;
  await Promise.all(Array.from({ length: workers }, async () => {
    while (next < count) await send(next++);
  }));
}

async function request(url, method = 'GET') {
  const response = await fetch(url, { method, redirect: 'manual', signal: AbortSignal.timeout(15000) });
  const body = await response.text();
  return { status: response.status, headers: response.headers, body };
}

test('concurrent browsing, exact HTTP limits, rendered throttling and natural recovery', async t => {
  assert.equal(process.env.HT_DISPOSABLE_STACK, '1');
  const isolatedRunner = process.env.GITHUB_ACTIONS === 'true' && offset === 0;
  assert.ok(isolatedRunner || (Number.isInteger(offset) && offset > 0 && offset < 56000),
    'Use a separate loopback port for local testing');
  const start = Date.now();
  const directory = web + '/sites';
  const results = directory + '?q=Machu';
  const guide = directory + '/machu-picchu';
  const session = api + '/auth/me';
  const write = api + '/account/queries';

  // Three directory reads, one guide, one optional gallery and one session check per journey.
  await concurrent(60, 6, async () => {
    for (const url of [directory, results, guide, session, results]) {
      const { status, body } = await request(url);
      assert.equal(status, url === session ? 401 : 200, url);
      if (url !== session) assert.ok(body.includes(url === directory ? 'Angkor Wat' : 'Machu Picchu'), url);
    }
  });
  t.diagnostic('All 60 journeys completed in ' + (Date.now() - start) + ' ms');

  // Each page above costs one read. The footer is read at most twice within the minute, two reads each time, for all
  // pages together. The remaining 296 must fit. Use guest requests so no account is changed.
  await concurrent(296, 20, async () => assert.equal((await request(session)).status, 401));
  await concurrent(5, 5, () => request(session));
  await concurrent(100, 12, async () => assert.equal((await request(write, 'POST')).status, 401));
  const blocked = await Promise.all([
    request(session), request(write, 'POST'), request(directory), request(guide), request(web + '/about'),
  ]);
  for (const { status, headers } of blocked) {
    assert.equal(status, 429);
    assert.match(headers.get('cache-control'), /no-store/);
    assert.match(headers.get('retry-after'), /^(?:[1-9]|[1-5][0-9]|60)$/);
  }
  assert.match(JSON.parse(blocked[0].body).error, /Too many requests/);
  assert.equal((await request(web + '/backend/healthz')).status, 200);
  assert.ok(Date.now() - start < 60000, 'The burst must fit in one window');

  // The test waits for the server's own retry interval. Never reset the limiter.
  await delay(1000 * Math.max(...blocked.map(r => Number(r.headers.get('retry-after')))) + 1000);
  assert.equal((await request(directory)).status, 200);
  assert.equal((await request(write, 'POST')).status, 401);
});
