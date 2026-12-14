// Unit test — safeReturnPath / signInUrl: the post-login redirect only accepts known public routes.
// The TypeScript source is transpiled in memory and imported as a data: module, so the real code is tested
// without a bundler or a running server. Run with: npm test

import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import ts from 'typescript';
const source = readFileSync(new URL('../src/features/auth/lib/auth-return.ts', import.meta.url), 'utf8');
const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.ESNext } });
const { safeReturnPath, signInUrl } = await import('data:text/javascript;base64,' + Buffer.from(outputText).toString('base64'));

test('sign-in returns to the heritage site or programme that required membership', () => {
  assert.equal(safeReturnPath('/sites/angkor-wat'), '/sites/angkor-wat');
  assert.equal(safeReturnPath('/events/temple-walk-angkor'), '/events/temple-walk-angkor');
  assert.equal(signInUrl('/events/temple-walk-angkor'), '/login?next=%2Fevents%2Ftemple-walk-angkor');
});

test('return paths cannot redirect to another origin or privileged routes', () => {
  for (const value of [null, '', '//example.com', '/\\example.com', 'https://example.com', '/admin', '/sites/%2f%2fexample.com', '/sites/../admin', '/account?next=https://example.com']) {
    assert.equal(safeReturnPath(value), '/account', String(value));
  }
});
