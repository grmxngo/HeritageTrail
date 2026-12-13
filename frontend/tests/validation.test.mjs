// Unit tests for shared form validation rules. Run with: npm test

import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import ts from 'typescript';

const source = readFileSync(new URL('../src/lib/validation.ts', import.meta.url), 'utf8');
const { outputText } = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 },
});
const {
  validateRequired,
  validateEmail,
  validatePassword,
  validateFields,
  firstErrorKey,
} = await import('data:text/javascript;base64,' + Buffer.from(outputText).toString('base64'));

test('validateRequired rejects empty and whitespace-only values', () => {
  assert.equal(validateRequired('', 'Name'), 'Name is required.');
  assert.equal(validateRequired('   \t\n ', 'Subject'), 'Subject is required.');
  assert.equal(validateRequired('  Ada Lovelace ', 'Name'), undefined);
});

test('validateEmail catches missing and malformed addresses and trims valid ones', () => {
  assert.equal(validateEmail(''), 'Email is required.');
  assert.equal(validateEmail('   '), 'Email is required.');
  assert.match(validateEmail('invalid-email'), /valid email/);
  assert.match(validateEmail('user@domain'), /valid email/);
  assert.equal(validateEmail('  visitor@heritagetrail.org  '), undefined);
});

test('validatePassword enforces presence and minimum length', () => {
  assert.equal(validatePassword(''), 'Password is required.');
  assert.equal(validatePassword('short', 8), 'Password must be at least 8 characters.');
  assert.equal(validatePassword('Demo123!', 8), undefined);
  assert.equal(validatePassword('x', 1), undefined);
});

test('validateFields collects only failing fields and firstErrorKey picks the first', () => {
  const errors = validateFields({
    name: () => validateRequired('', 'Name'),
    email: () => validateEmail('bad'),
    message: () => validateRequired('Hello', 'Message'),
  });
  assert.deepEqual(errors, {
    name: 'Name is required.',
    email: 'Enter a valid email address (for example, name@example.com).',
  });
  assert.equal(firstErrorKey(errors), 'name');

  const valid = validateFields({
    name: () => validateRequired('Ada', 'Name'),
    email: () => validateEmail('ada@example.com'),
  });
  assert.deepEqual(valid, {});
  assert.equal(firstErrorKey(valid), undefined);
});

test('FIELD_LIMITS matches every entry in shared/contracts/fields.json', async () => {
  const contracts = JSON.parse(readFileSync(new URL('../../shared/contracts/fields.json', import.meta.url), 'utf8'));
  const fieldLimitsRaw = readFileSync(new URL('../src/lib/field-limits.ts', import.meta.url), 'utf8')
    .replace("import contracts from '../../../shared/contracts/fields.json';", `const contracts = ${JSON.stringify(contracts)};`);
  const { outputText: limitsJs } = ts.transpileModule(fieldLimitsRaw, {
    compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 },
  });
  const { fieldMax, FIELD_LIMITS } = await import('data:text/javascript;base64,' + Buffer.from(limitsJs).toString('base64'));
  assert.ok(contracts.length >= 16);
  for (const entry of contracts) {
    assert.equal(fieldMax(entry.page, entry.field), entry.max);
  }
  assert.equal(FIELD_LIMITS.sites.q, fieldMax('/sites', 'q'));
  assert.equal(FIELD_LIMITS.siteInvite.email, fieldMax('/sites/:siteSlug', 'email'));
});
