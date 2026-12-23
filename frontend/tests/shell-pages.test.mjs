// The frame around every page: session check, layout, error pages, install manifest and generated images.
import test, { afterEach, mock } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync } from 'node:fs';
import { createRequire } from 'node:module';
import React from 'react';
import { renderElement, visibleText } from './support/render.mjs';

const require = createRequire(import.meta.url);
const { AUTH_COOKIE_NAME } = require('../src/lib/domain-contracts.ts');
// Next reads cookies from the current request. A test has none, so it supplies the jar.
let ticket;
const headers = require.resolve('next/headers');
require(headers);
require.cache[headers].exports = {
  cookies: async () => ({ get: name => name === AUTH_COOKIE_NAME && ticket ? { value: ticket } : undefined }),
};
const layout = require('../app/layout.tsx');
const shell = async () => renderElement(await require('../src/components/layout/PublicShell.tsx').default({ children: 'Page text' }));
afterEach(() => { mock.restoreAll(); ticket = undefined; });

test('a visitor without a cookie gets the public menu and no session request', async () => {
  const fetched = mock.method(globalThis, 'fetch', async () => assert.fail('No request is needed'));
  const html = await shell();
  assert.match(html, /href="\/login"/);
  assert.doesNotMatch(html, /href="\/account"/);
  assert.equal(fetched.mock.callCount(), 0);
});

test('a valid session shows the account and sends the cookie to the API only', async () => {
  ticket = 'a b;c';
  const fetched = mock.method(globalThis, 'fetch', async () => Response.json({ role: 'user' }));
  const html = await shell();
  assert.match(html, /href="\/account"/);
  assert.doesNotMatch(html, /href="\/login"/);
  const [url, init] = fetched.mock.calls[0].arguments;
  assert.equal(new URL(url).pathname, '/api/v1/auth/me');
  assert.equal(init.headers.Cookie, AUTH_COOKIE_NAME + '=a%20b%3Bc');
  assert.equal(init.redirect, 'error');
});

for (const [role, path] of [['admin', '/admin'], ['coordinator', '/staff']]) {
  test(`the ${role} can return to their workspace from the public menu`, async () => {
    ticket = 'staff-session';
    mock.method(globalThis, 'fetch', async () => Response.json({ role }));
    const html = await shell();
    assert.ok(html.includes(`href="${path}"`));
    assert.doesNotMatch(html, /href="\/login"/);
  });
}

for (const [reason, answer] of [
  ['a response without a role', async () => Response.json({})],
  ['an expired session', async () => new Response(null, { status: 401 })],
  ['a broken API', async () => new Response(null, { status: 500 })],
  ['an unreachable API', async () => { throw new TypeError('fetch failed'); }],
]) {
  test(`${reason} leaves the page readable as a visitor`, async () => {
    ticket = 'old';
    mock.method(globalThis, 'fetch', answer);
    const html = await shell();
    assert.match(html, /Page text/);
    assert.match(html, /href="\/login"/);
  });
}

test('the frame has one main region that the skip link reaches', async () => {
  const html = await shell();
  assert.match(html, /<a class="skip-link" href="#main-content">/);
  assert.equal(html.match(/<main/g).length, 1);
  assert.match(html, /<main id="main-content"/);
});

test('the root layout declares the language and the shared titles', async () => {
  const html = layout.default({ children: 'Page text' });
  assert.equal(html.props.lang, 'en');
  assert.equal(layout.metadata.title.template, '%s | HeritageTrail');
  assert.equal(layout.viewport.width, 'device-width');
});

test('the 404 page leads back to known pages', async () => {
  const html = await renderElement(React.createElement(require('../app/not-found.tsx').default));
  assert.match(html, /<h1[^>]*>Page not found/);
  assert.match(html, /href="\/"/);
  assert.match(html, /href="\/sites"/);
});

const errorPage = (file, digest) => renderElement(React.createElement(require('../app/' + file).default, {
  error: Object.assign(new Error('Internal address 10.0.0.1'), { digest }), reset() {},
}));
for (const file of ['error.tsx', 'global-error.tsx']) {
  test(`${file} offers another try and hides technical details`, async () => {
    const html = await errorPage(file, '123456');
    assert.match(html, /role="alert"/);
    assert.match(html, /<button[^>]*>\s*Try again/);
    assert.doesNotMatch(html, /10\.0\.0\.1|123456/);
  });
}
for (const [digest, seconds] of [['HT_LIMIT_1', 1], ['HT_LIMIT_30', 30], ['HT_LIMIT_60', 60]]) {
  test(`a visitor over the limit is asked to wait ${seconds} s`, async () => {
    assert.match(visibleText(await errorPage('error.tsx', digest)), new RegExp(`wait ${seconds} seconds`));
  });
}
for (const digest of ['HT_LIMIT_0', 'HT_LIMIT_100', 'HT_LIMIT_', 'xHT_LIMIT_5', undefined]) {
  test(`the digest ${digest} is not mistaken for a waiting time`, async () => {
    assert.doesNotMatch(await errorPage('error.tsx', digest), /seconds/);
  });
}

test('the install manifest lists icons that exist', () => {
  const { icons, start_url: start } = require('../app/manifest.ts').default();
  assert.equal(start, '/');
  for (const { src } of icons) {
    assert.ok(existsSync(new URL('../public' + src, import.meta.url)) || existsSync(new URL('../app' + src + '.tsx', import.meta.url)), src);
  }
});

for (const file of ['icon.tsx', 'apple-icon.tsx', 'opengraph-image.tsx']) {
  test(`${file} draws a PNG of the declared size`, async () => {
    const image = require('../app/' + file);
    const bytes = Buffer.from(await (await image.default()).arrayBuffer());
    assert.equal(image.contentType, 'image/png');
    assert.equal(bytes.toString('latin1', 1, 4), 'PNG');
    assert.deepEqual({ width: bytes.readUInt32BE(16), height: bytes.readUInt32BE(20) }, image.size);
  });
}
