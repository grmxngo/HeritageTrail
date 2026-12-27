import { randomUUID } from 'node:crypto';

export async function signUp(page, web, overrides = {}) {
  const data = { name: 'Site visitor', email: randomUUID() + '@example.test',
    password: randomUUID(), occupation: 'Student', ...overrides };
  await page.goto(web + '/login');
  await page.getByRole('link', { name: 'Register', exact: true }).click();
  for (const key of ['name', 'occupation', 'email', 'password']) {
    await page.locator('#' + key).fill(data[key]);
  }
  await page.locator('main form button[type=submit]').click();
  await page.waitForURL(web + '/account');
  await page.getByRole('heading', { name: data.name, exact: true }).waitFor();
  return data;
}

export async function signOut(page, web) {
  await page.getByRole('button', { name: 'Account menu' }).click();
  await page.getByRole('button', { name: 'Log out' }).click();
  await page.waitForURL(web + '/');
}
