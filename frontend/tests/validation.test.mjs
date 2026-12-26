// Unit tests for shared form validation rules and field-limit contracts. Run with: npm test

import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

import {
  validateRequired,
  validateEmail,
  validatePassword,
  validateFields,
  firstErrorKey,
} from '../src/lib/validation.ts';
import { fieldMax, FIELD_LIMITS } from '../src/lib/field-limits.ts';

test('validateRequired rejects empty and whitespace-only values', () => {
  assert.equal(validateRequired('', 'Name'), 'Name is required.');
  assert.equal(validateRequired('   \t\n ', 'Subject'), 'Subject is required.');
  assert.equal(validateRequired('\u200b\u200d\ufeff', 'Name'), 'Name is required.', 'zero-width characters only');
  assert.equal(validateRequired('می\u200cخواهم', 'Name'), undefined, 'a joiner inside a word');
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
  assert.equal(validatePassword('Test123!', 8), undefined);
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

test('FIELD_LIMITS matches every entry in shared/contracts/fields.json', () => {
  const contracts = JSON.parse(readFileSync(new URL('../../shared/contracts/fields.json', import.meta.url), 'utf8'));
  assert.ok(contracts.length >= 16);
  for (const entry of contracts) {
    assert.equal(fieldMax(entry.page, entry.field), entry.max);
  }
  assert.equal(FIELD_LIMITS.sites.q, fieldMax('/sites', 'q'));
  assert.equal(FIELD_LIMITS.siteInvite.email, fieldMax('/sites/:siteSlug', 'email'));
});
