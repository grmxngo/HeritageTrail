// Run from the checkout root after docker compose build. Never use the user's database.
import { execFileSync } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';

const suites = {
  public: ['navigation', 'account', 'members', 'passwords'],
  visitor: ['visitor'],
  stack: ['stack'],
  publishing: ['publishing'],
  attendance: ['attendance'],
  booking: ['booking'],
  help: ['help'],
  stories: ['stories'],
};
const requested = process.argv.slice(2);
const order = requested.length ? requested : Object.keys(suites);
suites.rates = ['rate-limit'];
for (const name of order) if (!Object.hasOwn(suites, name)) throw Error('Unknown suite ' + name);
const offset = Number(process.env.HT_TEST_PORT_OFFSET ?? 10000);
if (!Number.isInteger(offset) || offset < 1 || offset > 56334) throw Error('Invalid port offset');
const images = process.env.HT_IMAGE_PREFIX || process.env.COMPOSE_PROJECT_NAME || 'heritagetrail';
const web = 'http://127.0.0.1:' + (3200 + offset);
if (process.env.AUDIT_WEB_URL && process.env.AUDIT_WEB_URL !== web) throw Error('Conflicting AUDIT_WEB_URL');
const failed = [];
for (const name of order) {
  const project = 'hte2e' + randomUUID().replaceAll('-', '');
  const dir = mkdtempSync(resolve(tmpdir(), 'ht-e2e-'));
  const env = {
    ...process.env, COMPOSE_PROJECT_NAME: project, COMPOSE_FILE: resolve('compose.yaml'),
    COMPOSE_DISABLE_ENV_FILE: '1', HT_MAIL_FILE: resolve(dir, 'disabled'),
    HT_ADMIN_EMAIL: 'admin@heritagetrail.local', HT_ADMIN_PASSWORD: 'OnlyForBrowserTests6', HT_SEED: 'Catalogue',
    HT_IMAGE_PREFIX: images, HT_IMAGE_TAG: process.env.HT_IMAGE_TAG || 'local',
    HT_WEB_PORT: String(3200 + offset), HT_API_PORT: String(5382 + offset),
    HT_MONGO_PORT: '0', // Let Docker assign a free loopback port for this test stack.
    HT_STORAGE_PORT: String(9200 + offset), HT_CONSOLE_PORT: String(9201 + offset),
    HT_PUBLIC_URL: web, HT_S3_PUBLIC: 'http://127.0.0.1:' + (9200 + offset) + '/heritagetrail',
    AUDIT_WEB_URL: web, HT_DISPOSABLE_STACK: '1', HT_TEST_PORT_OFFSET: String(offset),
  };
  const compose = (...args) => execFileSync('docker', ['compose', '-p', project, '-f', env.COMPOSE_FILE, ...args],
    { env, stdio: 'inherit' });
  console.log('Starting', name, project);
  try {
    compose('up', '-d', '--wait', '--wait-timeout', '600', '--no-build', '--pull', 'missing');
    const files = suites[name].map(file => fileURLToPath(new URL(file + (name === 'rates' ? '.stack.mjs' : '.browser.mjs'), import.meta.url)));
    execFileSync(process.execPath, ['--test', '--test-concurrency=1', ...files], { env, stdio: 'inherit' });
  } catch (error) {
    console.error(name, error.message);
    failed.push(name);
  } finally {
    compose('down', '--volumes', '--timeout', '5');
    rmSync(dir, { recursive: true });
  }
}
if (failed.length) throw Error('Failed suites ' + failed.join(', '));
