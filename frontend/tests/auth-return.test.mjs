// Unit test — safeReturnPath / signInUrl: the post-login redirect only accepts known public routes.
import test from 'node:test';
import assert from 'node:assert/strict';

import { safeReturnPath, signInUrl, workspace } from '../src/features/auth/lib/auth-return.ts';

test('the login workspace follows the session role, never a supplied route', () => {
  assert.equal(workspace('admin').href, '/admin');
  assert.equal(workspace('coordinator').href, '/coordinator');
  assert.equal(workspace('user').href, '/account');
  assert.equal(workspace('/admin').href, '/account');
});

test('sign-in returns to the heritage site or programme that required membership', () => {
  assert.equal(signInUrl('/sites/petra#share'), '/login?next=%2Fsites%2Fpetra%23share');
  assert.equal(safeReturnPath('/sites/angkor-wat'), '/sites/angkor-wat');
  assert.equal(safeReturnPath('/events/temple-walk-angkor'), '/events/temple-walk-angkor');
  assert.equal(signInUrl('/events/temple-walk-angkor'), '/login?next=%2Fevents%2Ftemple-walk-angkor');
});

test('return paths cannot redirect to another origin or privileged routes', () => {
  for (const value of [undefined, null, '/sites/petra#other', '/sites/petra#share?email=someone', '/events/tour#share', '/sites/petra%23share', ['/sites/petra'], '', '//example.com', '/\\example.com', 'https://example.com', '/admin', '/sites/%2f%2fexample.com', '/sites/../admin', '/account?next=https://example.com']) {
    assert.equal(safeReturnPath(value), '/account', String(value));
  }
});
