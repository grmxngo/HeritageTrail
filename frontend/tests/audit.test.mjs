import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { Ledger, reviewEvidence } from './oracles/results.mjs';
import { allowsAuditRequest, isStackFixture } from './oracles/contracts.mjs';
import { brandSync, tokenParity } from './oracles/static.mjs';
import { flattenTokens } from '../build/tokens.mjs';

test('generated tokens preserve the public CSS contract and reject collisions', () => {
  const tokens = flattenTokens({ color: { inkMuted: '#888' }, motion: { easeOut: 'linear', fast: '120ms' },
    fluid: { space: { '2xl': '6rem' } }, layout: { maxWidth: '1920px' } });
  assert.deepEqual(tokens, { '--ink-muted': '#888', '--ease-out': 'linear', '--motion-fast': '120ms',
    '--space-2xl': '6rem', '--max-width': '1920px' });
  assert.throws(() => flattenTokens({ ui: { a: 1 }, layout: { a: 2 } }), /Duplicate/);
});

test('sprite and favicon embed the canonical mark', () => {
  const asset = name => fs.readFileSync(new URL('../../shared/brand/' + name, import.meta.url), 'utf8');
  const shape = asset('identity/mark.svg').trim().replace(/^<svg[^>]*>|<\/svg>$/g, '');
  assert.ok(asset('generated/sprite.svg').includes(shape + '</symbol>'));
  assert.ok(asset('identity/favicon.svg').includes(shape + '</g>'));
});

function fixture(t) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'ht-audit-test-'));
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
  return dir;
}

test('required checks that never execute block acceptance', t => {
  const ledger = new Ledger(path.join(fixture(t), 'report.json'));
  ledger.plan('a', 'a11y'); ledger.plan('b', 'integrity');
  ledger.set('a', 'PASS');
  assert.equal(ledger.summary().status, 'SKIP'); assert.equal(ledger.exitCode(), 3);
  assert.deepEqual(ledger.summary().coverage, { planned: 2, executed: 1 });
});

test('exceptions preserve prior evidence and cannot become PASS', async t => {
  const ledger = new Ledger(path.join(fixture(t), 'report.json'));
  ledger.plan('a', 'a11y'); ledger.plan('b', 'integrity'); ledger.set('a', 'PASS', { count: 3 });
  await ledger.run('b', () => { throw new Error('Browser disconnected'); });
  const saved = JSON.parse(fs.readFileSync(ledger.file));
  assert.equal(saved.status, 'ERROR'); assert.equal(saved.results[0].evidence.count, 3);
  assert.equal(ledger.exitCode(), 2);
});

test('a check without explicit result is a harness error', async t => {
  const ledger = new Ledger(path.join(fixture(t), 'report.json')); ledger.plan('a', 'layout');
  await ledger.run('a', () => undefined); assert.equal(ledger.summary().status, 'ERROR');
  assert.throws(() => ledger.plan('a', 'layout'), /Duplicate/);
});

test('audit blocks destructive requests and authentication on foreign origins', () => {
  const origins = ['http://127.0.0.1:5182'];
  for (const method of ['POST', 'DELETE', 'PUT', 'PATCH']) assert.equal(allowsAuditRequest(method, origins[0] + '/admin/sites/abc/delete', origins), false);
  assert.equal(allowsAuditRequest('POST', origins[0] + '/auth/login', origins), true);
  assert.equal(allowsAuditRequest('DELETE', origins[0] + '/auth/login', origins), false);
  assert.equal(allowsAuditRequest('POST', 'https://foreign.test/auth/login', origins), false);
});

test('brand mirror detects extra files as well as missing files', t => {
  const root = fixture(t);
  for (const dir of ['shared/brand', 'frontend/public/brand']) fs.mkdirSync(path.join(root, dir), { recursive: true });
  fs.writeFileSync(path.join(root, 'shared/brand/a.svg'), 'mark');
  fs.writeFileSync(path.join(root, 'frontend/public/brand/a.svg'), 'mark');
  assert.equal(brandSync(root).status, 'PASS');
  fs.writeFileSync(path.join(root, 'frontend/public/brand/old.svg'), 'orphan');
  assert.equal(brandSync(root).status, 'FAIL');
});

test('token comparison detects canonical value changes, not merely names', t => {
  const root = fixture(t);
  fs.mkdirSync(path.join(root, 'shared/design'), { recursive: true });
  fs.mkdirSync(path.join(root, 'frontend/src/styles'), { recursive: true });
  fs.writeFileSync(path.join(root, 'shared/design/tokens.json'), '{"color":{"ink":"#123456"}}');
  fs.writeFileSync(path.join(root, 'frontend/src/styles/tokens.generated.css'), ':root{--ink:#123456}');
  assert.equal(tokenParity(root).status, 'PASS');
  fs.writeFileSync(path.join(root, 'frontend/src/styles/tokens.generated.css'), ':root{--ink:#654321}');
  assert.equal(tokenParity(root).status, 'FAIL');
});

test('manual review requires matching source and identifiable evidence', t => {
  const file = path.join(fixture(t), 'review.json');
  fs.writeFileSync(file, JSON.stringify({ sourceHash: 'old', reviews: { art: { status: 'PASS' } } }));
  assert.equal(reviewEvidence(file, 'art', 'current').status, 'SKIP');
  assert.equal(reviewEvidence(undefined, 'art', 'current').status, 'SKIP');
});

test('unavailable services/browser still produce a complete planned report', t => {
  const dir = fixture(t);
  const run = spawnSync(process.execPath, ['tests/oracles/run-audit.mjs', '--out', dir], {
    cwd: path.resolve(import.meta.dirname, '..'), encoding: 'utf8', timeout: 45000,
    env: { ...process.env, CHROME_PATH: path.join(dir, 'missing-browser'), AUDIT_API_URL: 'http://127.0.0.1:1', AUDIT_WEB_URL: 'http://127.0.0.1:1' }
  });
  assert.equal(run.status, 2, run.stderr);
  const report = JSON.parse(fs.readFileSync(path.join(dir, 'report.json')));
  assert.equal(report.status, 'ERROR'); assert.ok(report.coverage.planned > 100);
  assert.ok(report.counts.SKIP > 0);
  assert.ok(report.results.some(r => r.id === 'content-contract' && r.status === 'ERROR'));
});

test('public content audit recognises the integration test without rejecting ordinary copy', () => {
  const id = 'eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee';
  assert.equal(isStackFixture(id), true);
  assert.equal(isStackFixture('Updated by the organisation ' + id), true);
  assert.equal(isStackFixture('Interest is how a one-off becomes a fixture.'), false);
  assert.equal(isStackFixture('Image ' + id + '.webp'), false);
  assert.equal(isStackFixture(null), false);
});
