// Standalone drill. Only random new Compose projects are ever stopped, killed or removed.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { mkdtempSync, readFileSync, writeFileSync, rmSync, realpathSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { setTimeout as delay } from 'node:timers/promises';
import { launchBrowser } from './support/browser.mjs';
import { files } from './media-files.mjs';

const cwd = fileURLToPath(new URL('../../', import.meta.url));
const dir = mkdtempSync(join(tmpdir(), 'ht-recovery-'));
const config = join(dir, 'ports.yaml');
const backup = join(dir, 'backup');
const source = 'htdrill' + randomUUID().replaceAll('-', '');
const target = source + 'restored';
const web = 'http://127.0.0.1:24200', api = 'http://127.0.0.1:26382';
const env = { ...process.env, HT_PUBLIC_URL: web, HT_S3_PUBLIC: 'http://127.0.0.1:30200/heritagetrail',
  HT_IMAGE_PREFIX: source, HT_IMAGE_TAG: "local", HT_ADMIN_EMAIL: 'admin@heritagetrail.local', HT_ADMIN_PASSWORD: 'OnlyForBrowserTests6', HT_MAIL_FILE: join(dir, 'disabled') };
writeFileSync(config, `services:
  storage:
    ports: !override
      - "127.0.0.1:30200:9000"
  api:
    image: ${source}-api:local
    env_file: !reset []
    ports: !override
      - "127.0.0.1:26382:8080"
  web:
    image: ${source}-web:local
    ports: !override
      - "127.0.0.1:24200:3000"
`);
const run = (cmd, args) => execFileSync(cmd, args, { cwd, env, encoding: 'utf8', stdio: 'pipe',
  maxBuffer: 8 * 1024 * 1024 }).trim();
const compose = (project, ...args) => run('docker',
  ['compose', '-p', project, '-f', 'compose.yaml', '-f', config, ...args]);
const recover = (...args) => run(process.platform === 'win32' ? 'python' : 'python3',
  ['docker/recovery.py', ...args]);
const mongo = (project, js) => compose(project, 'exec', '-T', 'mongo', 'mongosh', '--quiet', 'heritagetrail', '--eval', js);
const counts = project => mongo(project, `
  for(const n of db.getCollectionNames().sort()) {
    const h=require('crypto').createHash('sha256');
    const c=db.getCollection(n);
    c.find({}).sort({_id:1}).forEach(x=>h.update(EJSON.stringify(x,{relaxed:false})));
    h.update(EJSON.stringify(c.getIndexes().sort((a,b)=>a.name.localeCompare(b.name))));
    print(n, c.countDocuments({}), h.digest('hex'));
  }`);
const status = async url => (await fetch(url, { signal: AbortSignal.timeout(5000) })).status;
const readBytes = async url => {
  const res = await fetch(url, { signal: AbortSignal.timeout(10000) });
  assert.equal(res.status, 200);
  return Buffer.from(await res.arrayBuffer());
};
const fresh = p => {
  assert.equal(run('docker', ['ps', '-aq', '--filter', 'label=com.docker.compose.project=' + p]), '');
  assert.equal(run('docker', ['volume', 'ls', '-q', '--filter', 'label=com.docker.compose.project=' + p]), '');
};
fresh(source);
fresh(target);
let browser;
try {
  console.log('Starting isolated source', source);
  compose(source, 'up', '--build', '-d', '--wait', '--wait-timeout', '600');
  compose(source, 'exec', '-T', 'api', 'sh', '-c', 'test -z "$GMAIL_ADDRESS" && test -z "$GMAIL_APP_PASSWORD"');
  browser = await launchBrowser();
  const admin = await browser.newPage();
  const member = await browser.newContext();
  const request = async (client, path, data) => {
    const res = await client.request.fetch(api + '/api/v1' + path, {
      method: data ? 'POST' : 'GET', headers: { Origin: web }, data
    });
    assert.equal(res.status(), 200, path);
    return res.json();
  };
  const credentials = { email: randomUUID() + '@example.test', password: randomUUID() };
  await request(member, '/auth/register', { ...credentials, name: 'Recovery exercise', occupation: 'Student' });
  const interest = '/events/temple-walk-angkor/interest';
  const { startDate, registrationClosesAt, attendanceVersion } = await request(member, interest);
  await request(member, interest, { interested: true, startDate, registrationClosesAt, attendanceVersion });
  await request(member, '/account/queries', { operationId: randomUUID(), subject: 'Restore proof', message: 'Where is the meeting point?' });
  const account = await request(member, '/account');
  assert.equal(account.events.length, 1);
  assert.equal(account.queries.length, 1);
  await admin.goto(web + '/login');
  await admin.locator('[name=email]').fill(env.HT_ADMIN_EMAIL);
  await admin.locator('[name=password]').fill(env.HT_ADMIN_PASSWORD);
  await admin.locator('main button[type=submit]').click();
  await admin.waitForURL(web + '/admin');
  await admin.goto(web + '/admin/stories');
  await admin.getByRole('link', { name: 'Write a story' }).click();
  await admin.locator('#title').fill('Unpublished field notes');
  await admin.locator('#body').fill('Recovery draft');
  await admin.getByRole('button', { name: 'Save draft' }).click();
  await admin.getByText('Story saved. Draft.').waitFor();
  const editor = admin.url();
  const published = await request(member, '/stories');
  assert.ok(published.length >= 3);
  const photo = await readBytes(api + '/images/sites/petra/img0.jpg');
  const upload = async caption => {
    await admin.goto(api + '/admin/gallery');
    await admin.locator('#photo').setInputFiles({ name: 'petra.jpg', mimeType: 'image/jpeg', buffer: photo });
    await admin.locator('#caption').fill(caption);
    await admin.getByRole('button', { name: 'Add image' }).click();
    await admin.getByText(caption, { exact: true }).first().waitFor();
    const item = (await request(member, '/gallery')).find(x => x.caption === caption);
    assert.ok(item);
    assert.match(item.imageUrl, /^\/images\/uploads\/[a-f0-9]{32}\.webp$/);
    assert.equal(await status(api + item.imageUrl), 200);
    // Inspect storage directly while the API is stopped.
    item.object = env.HT_S3_PUBLIC + '/' + item.imageUrl.split('/').at(-1);
    return item;
  };
  const remove = async item => {
    const path = '/admin/gallery/' + item.id + '/delete';
    const token = await admin.locator('form[action="' + path + '"] input[name=__RequestVerificationToken]').inputValue();
    const response = await admin.request.post(api + path, { form: { __RequestVerificationToken: token },
      maxRedirects: 0, timeout: 90000 });
    assert.equal(response.status(), 302);
    assert.ok(!(await request(member, '/gallery')).some(x => x.id === item.id));
  };
  const keep = await upload('Preserved upload');
  const beforeUpload = await readBytes(keep.object);
  const retire = await upload('Interrupted removal');
  compose(source, 'stop', 'storage');
  await remove(retire);
  const pending = () => Number(mongo(source, 'print(db.assetDeletions.countDocuments({Staged:false,Attempts:{$gte:1}}))'));
  assert.equal(pending(), 1, 'Storage failed but no durable job remains');
  await admin.goto(api + '/admin');
  await admin.getByText(/awaiting removal from storage/).waitFor();
  console.log('PASS database commit with object store offline, one failed job retained, staff warning visible');
  compose(source, 'kill', '-s', 'SIGKILL', 'api');
  compose(source, 'start', '--wait', '--wait-timeout', '90', 'storage');
  assert.equal(await status(retire.object), 200, 'File must still exist before retry');
  compose(source, 'start', '--wait', '--wait-timeout', '120', 'api');
  for (let i = 0; i < 32 && pending(); i++) await delay(2000);
  assert.equal(pending(), 0);
  assert.ok([403, 404].includes(await status(retire.object)));
  assert.deepEqual(await readBytes(keep.object), beforeUpload);
  await admin.reload();
  assert.equal(await admin.getByText(/awaiting removal from storage/).count(), 0);
  await admin.goto(api + '/admin/gallery');
  console.log('PASS SIGKILL and restart, job drained, retired object unreadable, other upload intact');

  const before = counts(source);
  console.log(recover('backup', backup, '--project', source));
  const archive = join(backup, 'keys.tar.gz');
  const saved = readFileSync(archive);
  const broken = Buffer.from(saved);
  broken[Math.floor(broken.length / 2)] ^= 1;
  writeFileSync(archive, broken);
  assert.throws(() => recover('restore', backup, '--project', target), /Checksum mismatch/);
  fresh(target);
  writeFileSync(archive, saved);
  assert.throws(() => recover('restore', backup, '--project', source), /over source/);
  console.log('PASS checksum mismatch blocked before allocation, source refused');
  await remove(keep);
  await request(member, interest, { interested: false, startDate, registrationClosesAt, attendanceVersion });
  assert.equal((await request(member, '/account')).events.length, 0);
  assert.ok([403, 404].includes(await status(keep.object)));
  compose(source, 'stop');
  console.log('PASS source changed after snapshot and taken offline');
  console.log(recover('restore', backup, '--project', target));
  assert.throws(() => recover('restore', backup, '--project', target), /already has volumes/);
  console.log('PASS occupied target refused');
  // Do not let the catalogue installer repair missing files and disguise a bad restore.
  compose(target, 'up', '--no-build', '--no-deps', '-d', '--wait', 'mongo', 'storage');
  assert.equal(counts(target), before, 'Stored documents or indexes differ before starting the application');
  assert.deepEqual(await readBytes(keep.object), beforeUpload);
  compose(target, 'up', '--no-build', '--no-deps', '-d', '--wait', 'api');
  compose(target, 'up', '--no-build', '--no-deps', '-d', '--wait', 'web');
  assert.equal(counts(target), before);
  console.log('PASS identical document and index fingerprints before and after boot in', before.split('\n').length, 'collections');
  assert.equal(await status(web + '/events'), 200);
  // The moment of the last visit moves with every reading.
  const steady = ({ seenAt, ...rest }) => rest;
  assert.deepEqual(steady(await request(member, '/account')), steady(account));
  const login = await browser.newContext();
  await request(login, '/auth/login', credentials);
  assert.deepEqual(steady(await request(login, '/account')), steady(account));
  assert.ok((await request(login, '/gallery')).some(x => x.id === keep.id && x.imageUrl === keep.imageUrl));
  await admin.goto(api + '/admin/gallery');
  assert.deepEqual(await readBytes(api + keep.imageUrl), beforeUpload);
  await admin.getByText(keep.caption, { exact: true }).first().waitFor();
  for (const path of files) assert.deepEqual(await readBytes(api + path), readFileSync(join(cwd, 'docker/media', path)), path);
  await admin.goto(editor);
  assert.equal(await admin.locator('#body').inputValue(), 'Recovery draft');
  assert.deepEqual(await request(member, '/stories'), published);
  await admin.goto(api + '/admin/gallery');
  console.log('PASS original admin and member cookies, fresh login, saved walk, question, upload and', files.length, 'catalogue files');
  await upload('Writable after restore');
  console.log('PASS new upload after restore without storage-init or reseeding');
} catch (error) {
  if (error.stderr) console.error(error.stderr.slice(-1800));
  throw error;
} finally {
  await browser?.close();
  for (const p of [target, source]) compose(p, 'down', '--volumes');
  for (const image of ['web', 'api', 'mongo', 'storage-init'].map(service => source + '-' + service + ':local')) {
    try { run('docker', ['image', 'rm', image]); } catch { /* Build may have failed. */ }
  }
  if (dirname(realpathSync(dir)) === realpathSync(tmpdir())) rmSync(dir, { recursive: true });
}
