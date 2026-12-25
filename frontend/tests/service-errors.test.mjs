// What a page receives when the API refuses, breaks or answers something unexpected.
import test from 'node:test';
import assert from 'node:assert/strict';
import { ApiError, createApiClient, isUnauthorized } from '../src/lib/api/http.ts';

const client = answer => createApiClient('http://api.test/', async () => answer());
const failure = async request => { try { await request; } catch (error) { return error; } assert.fail('The call must fail'); };

for (const status of [400, 401, 403, 404, 405, 408, 409, 410, 413, 415, 422, 429, 500, 501, 502, 503, 504]) {
  test(`HTTP ${status} keeps the message written by the API`, async () => {
    const error = await failure(client(() => Response.json({ error: 'Written by the API.' }, { status }))('/x'));
    assert.ok(error instanceof ApiError);
    assert.equal(error.status, status);
    assert.equal(error.message, 'Written by the API.');
    assert.equal(isUnauthorized(error), status === 401);
  });
  test(`HTTP ${status} with a framework problem uses its title`, async () => {
    const error = await failure(client(() => Response.json({ title: 'Problem title' }, { status }))('/x'));
    assert.equal(error.message, 'Problem title');
  });
  for (const [kind, body] of [['an HTML page', '<h1>Error</h1>'], ['an empty body', ''], ['a JSON null', 'null'], ['a non-text message', '{"error":{"a":1}}']]) {
    test(`HTTP ${status} with ${kind} gives a plain message`, async () => {
      const error = await failure(client(() => new Response(body, { status }))('/x'));
      assert.equal(error.status, status);
      assert.equal(error.message, status >= 500 ? 'Cannot reach the server. Please try again.' : `Request failed (${status}).`);
    });
  }
}
for (const [header, seconds] of [['1', 1], ['30', 30], ['60', 60], ['61', 60], ['0', 60], ['-5', 60], ['1.5', 60], ['soon', 60], ['', 60], [null, 60]]) {
  test(`a limit with Retry-After ${JSON.stringify(header)} asks visitors to wait ${seconds} s`, async () => {
    const headers = header === null ? {} : { 'Retry-After': header };
    const error = await failure(client(() => Response.json({ error: 'Slow down.' }, { status: 429, headers }))('/x'));
    assert.equal(error.digest, 'HT_LIMIT_' + seconds);
  });
}
for (const [kind, body] of [['HTML', '<p>ok</p>'], ['nothing', ''], ['half a document', '{"items":[']]) {
  test(`a successful status with ${kind} is reported as a server fault`, async () => {
    assert.equal((await failure(client(() => new Response(body))('/x'))).status, 502);
  });
}
