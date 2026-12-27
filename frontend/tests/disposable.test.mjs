import { test } from 'node:test';
import assert from 'node:assert/strict';
import { disposable } from './support/disposable.mjs';

test('a write suite refuses the normal demo, a missing target and inconsistent ports before browser startup', () => {
  const web = 'http://127.0.0.1:13200';
  const env = {
    HT_DISPOSABLE_STACK: '1', COMPOSE_PROJECT_NAME: 'hte2e' + 'a'.repeat(32),
    HT_TEST_PORT_OFFSET: '10000', AUDIT_WEB_URL: web, HT_PUBLIC_URL: web,
  };
  for (const override of [
    { COMPOSE_PROJECT_NAME: 'heritagetrail' }, { HT_DISPOSABLE_STACK: undefined },
    { HT_TEST_PORT_OFFSET: undefined }, { HT_TEST_PORT_OFFSET: '0' },
    { AUDIT_WEB_URL: undefined }, { HT_PUBLIC_URL: 'http://127.0.0.1:3200' },
    { HT_TEST_PORT_OFFSET: '13000' },
  ]) assert.throws(() => disposable({ ...env, ...override }), /Unsafe test target/);
});
