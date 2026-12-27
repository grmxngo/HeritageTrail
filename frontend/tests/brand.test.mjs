import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';

test('the public site loads the shared design tokens', () => {
  const css = fs.readFileSync(new URL('../app/globals.css', import.meta.url), 'utf8');
  assert.ok(css.includes('../../shared/brand/tokens.css'));
  const tokens = fs.readFileSync(new URL('../../shared/brand/tokens.css', import.meta.url), 'utf8');
  const names = [...tokens.matchAll(/(--[\w-]+)\s*:/g)].map(m => m[1]);
  assert.equal(new Set(names).size, names.length);
  for (const name of ['--ink', '--font-body', '--motion-fast', '--max-width']) assert.ok(names.includes(name));
});

test('sprite and favicon embed the canonical mark', () => {
  const asset = name => fs.readFileSync(new URL('../../shared/brand/' + name, import.meta.url), 'utf8');
  const shape = asset('identity/mark.svg').trim().replace(/^<svg[^>]*>|<\/svg>$/g, '');
  assert.ok(asset('generated/sprite.svg').includes(shape + '</symbol>'));
  assert.ok(asset('identity/favicon.svg').includes(shape + '</g>'));
});
