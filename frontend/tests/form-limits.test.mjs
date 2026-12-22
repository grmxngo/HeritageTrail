// The rules a visitor meets before a form is sent.
import test from 'node:test';
import assert from 'node:assert/strict';
import { validateEmail, validatePassword, validateRequired } from '../src/lib/validation.ts';
import { fieldMax } from '../src/lib/field-limits.ts';
import { safeReturnPath, signInUrl } from '../src/features/auth/lib/auth-return.ts';
import { siteSearchUrl } from '../src/features/sites/lib/site-search.ts';
import { countries, fieldLimits, programmes, sites } from './support/seed.mjs';

for (const email of ['a@b.co', 'first.last@example.com', 'first+tag@example.co.uk', 'user_name@sub.example.org',
  '1234@example.vn', "o'brien@example.ie", 'UPPER@EXAMPLE.COM', '  spaced@example.com  ', 'x-y@ex-ample.com']) {
  test(`accepts the address "${email}"`, () => assert.equal(validateEmail(email), undefined));
}
for (const email of ['plain', '@example.com', 'name@', 'name@example', 'a b@example.com', 'a@b c.com', 'a@@example.com',
  'a@example.', 'name@.', 'a@b@example.com', 'a\tb@example.com', 'name.example.com']) {
  test(`rejects the address ${JSON.stringify(email)}`, () => assert.match(validateEmail(email), /valid email/));
}
for (const blank of ['', ' ', '\t', '\n', '\r\n', '\u00a0', '\u3000', ' \t\n ']) {
  test(`treats ${JSON.stringify(blank)} as an empty field`, () => {
    assert.equal(validateRequired(blank, 'Name'), 'Name is required.');
    assert.equal(validateEmail(blank), 'Email is required.');
  });
}
for (let length = 0; length <= 12; length++) {
  test(`a password of ${length} characters is ${length < 8 ? 'refused' : 'accepted'}`, () => {
    assert.equal(validatePassword('p'.repeat(length)) === undefined, length >= 8);
  });
}
for (const { page, field, max } of fieldLimits) {
  test(`${page} ${field} uses the shared limit`, () => assert.equal(fieldMax(page, field), max));
}
for (const path of [...sites.map(site => '/sites/' + site.slug), ...programmes.map(item => '/events/' + item.slug)]) {
  test(`sign-in returns to ${path}`, () => {
    assert.equal(safeReturnPath(path), path);
    assert.equal(new URL(signInUrl(path), 'http://site.test').searchParams.get('next'), path);
  });
}
for (const path of ['http://other.test', 'https://other.test/sites/petra', '//other.test', '///other.test', '/\\other.test',
  'javascript:alert(1)', 'data:text/html,x', '/sites/petra/../../admin', '/sites/petra?next=//other.test', '/sites/Petra',
  '/sites/', '/events/', '/account/', '/login', '/register', '/admin/sites', '/backend/api/v1/account', ' /account',
  '/account ', '/account\n', '/sites/petra\n//other.test', '/events/walk#share', '/sites/petra#', '/sites/%70etra']) {
  test(`sign-in never returns to ${JSON.stringify(path)}`, () => assert.equal(safeReturnPath(path), '/account'));
}
for (const { name } of countries) {
  test(`a search for "${name}" survives the address bar`, () => {
    const url = new URL(siteSearchUrl({ query: name, category: 'Forts', page: 2 }), 'http://site.test');
    assert.equal(url.pathname, '/sites');
    assert.deepEqual([...url.searchParams], [['q', name], ['category', 'Forts'], ['page', '2']]);
  });
}
