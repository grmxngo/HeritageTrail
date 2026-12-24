// Renders the real route components in Node. Next normally supplies the JSX runtime, CSS modules and router.
import { createRequire, registerHooks } from 'node:module';
import React from 'react';
import { renderToReadableStream } from 'react-dom/server';

const require = createRequire(import.meta.url);
globalThis.React = React;
registerHooks({
  load(url, context, next) {
    if (url.endsWith('.css')) return { format: 'commonjs', source: 'module.exports = {}', shortCircuit: true };
    return next(url, context);
  },
});
// Pages ask for the login cookie. Outside a request there is none.
const headers = require.resolve('next/headers');
require(headers);
require.cache[headers].exports = { cookies: async () => ({ get: () => undefined, has: () => false }) };
const { AppRouterContext } = require('next/dist/shared/lib/app-router-context.shared-runtime');
const { PathnameContext, SearchParamsContext } = require('next/dist/shared/lib/hooks-client-context.shared-runtime');

export const route = path => require('../../app/' + path + 'page.tsx');

export async function renderPage(path, { slug, searchParams = {} } = {}) {
  const content = await route(path).default({ params: Promise.resolve({ slug }), searchParams: Promise.resolve(searchParams) });
  return renderElement(content, '/' + path.replace('[slug]', slug).replace(/\/$/, ''), searchParams);
}

export async function renderElement(content, pathname = '/', searchParams = {}) {
  const tree = React.createElement(AppRouterContext.Provider, { value: {} },
    React.createElement(PathnameContext.Provider, { value: pathname },
      React.createElement(SearchParamsContext.Provider, { value: new URLSearchParams(searchParams) }, content)));
  return (await new Response(await renderToReadableStream(tree)).text()).replaceAll('<!-- -->', '');
}

const entities = { amp: '&', lt: '<', gt: '>', quot: '"', '#x27': "'" };
export const decode = html => html.replace(/&(amp|lt|gt|quot|#x27);/g, (_, name) => entities[name]);

/** The text a visitor reads: no tags, scripts or repeated spaces. */
export const visibleText = html => decode(html.replace(/<script[\s\S]*?<\/script>/g, ' ').replace(/<[^>]+>/g, ' ')).replace(/\s+/g, ' ');
export const structuredData = html =>
  JSON.parse(/<script[^>]*application\/ld\+json[^>]*>([\s\S]*?)<\/script>/.exec(html)[1])['@graph'];
