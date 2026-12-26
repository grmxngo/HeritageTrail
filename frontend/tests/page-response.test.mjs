// What a visitor sees when the API behind a staff page does not answer.
import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { once } from 'node:events';
import test from 'node:test';
import { PageResponse } from '../page-response.mjs';

test('a staff page explains that the service is down, and other answers stay as they are', async t => {
  const server = createServer({ ServerResponse: PageResponse }, (req, res) => {
    // Next answers like this when it cannot reach the API.
    res.statusCode = 500;
    if (req.url === '/other') res.setHeader('Content-Type', 'text/html');
    res.end(req.url === '/other' ? 'Another failure' : 'Internal Server Error');
  }).listen(0, '127.0.0.1');
  t.after(() => server.close());
  await once(server, 'listening');
  const ask = (path, accept) => fetch(`http://127.0.0.1:${server.address().port}${path}`, { headers: { accept } });

  const page = await ask('/admin', 'text/html,*/*;q=0.8');
  assert.equal(page.status, 503);
  assert.match(page.headers.get('content-type'), /text\/html/);
  assert.equal(page.headers.get('cache-control'), 'no-store');
  assert.match(await page.text(), /<h1>We couldn’t load this page<\/h1>/);

  const data = await ask('/backend/api/v1/sites', 'application/json');
  assert.equal(data.status, 500);
  assert.equal(await data.text(), 'Internal Server Error');
  assert.equal(await (await ask('/other', 'text/html')).text(), 'Another failure');
});
