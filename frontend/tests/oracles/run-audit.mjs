import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';
import { Ledger, sourceDigest, reviewEvidence } from './results.mjs';
import { brandSync, tokenParity, paletteParity } from './static.mjs';
import { navigate, revealContent, accessibility, layout, visualLanguage, renderedFonts, keyboard, reducedMotion, screenshot } from './browser.mjs';
import { contentContract, backendEvidence, frontendEvidence, formParity, allowsAuditRequest } from './contracts.mjs';
import { motionGeometry } from './motion.mjs';
import { navigationContract, mobileMenu, contrastStates, refusedContact, emptySearch, performanceSamples } from './states.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, '../../..');
const config = JSON.parse(fs.readFileSync(path.join(here, 'invariants.json')));
const fields = JSON.parse(fs.readFileSync(path.join(root, 'shared/contracts/fields.json')));
const requirements = JSON.parse(fs.readFileSync(path.join(here, 'requirements.json')));
const args = process.argv.slice(2);
function option(name) { const i = args.indexOf(name); if (i < 0) return undefined; if (!args[i + 1] || args[i + 1].startsWith('--')) throw new Error(`Missing value for ${name}`); return args[i + 1]; }
const output = path.resolve(option('--out') ?? path.join(root, '../review/audit', new Date().toISOString().replaceAll(':', '-')));
const web = (process.env.AUDIT_WEB_URL ?? 'http://127.0.0.1:3200').replace(/\/$/, '');
const api = (process.env.AUDIT_API_URL ?? 'http://127.0.0.1:5382').replace(/\/$/, '');
const sourceHash = sourceDigest(root);
const ledger = new Ledger(path.join(output, 'report.json'), { version: config.version, sourceHash, web, api,
  startedAt: new Date().toISOString(), node: process.version, requirements,
  policy: 'Read-only browser audit except authentication. Destructive checks run only in isolated backend tests. Required SKIP blocks acceptance.' });
const pageChecks = ['load', 'a11y', 'layout', 'visual', 'fonts', 'runtime', 'capture'];
const routes = [
  ...config.publicRoutes.map(route => ({ role: 'public', route })),
  { role: 'public', route: '/__audit_missing_page__', expectedStatus: 404 },
  { role: 'member', route: '/account' },
  { role: 'auth', route: '/auth/login' },
  ...config.adminRoutes.map(route => ({ role: 'admin', route }))
];
const pageId = (r, vp) => `${r.role}:${r.route}@${vp.name}`;
for (const [id, group] of Object.entries({ 'brand-sync': 'assets', 'token-parity': 'assets', 'palette': 'assets', 'backend-contracts': 'integrity',
  'frontend-tests': 'regression', 'content-contract': 'brief', browser: 'harness', 'motion-geometry': 'motion', navigation: 'brief', 'mobile-menu': 'interaction',
  'refused-contact': 'interaction', 'empty-search': 'interaction', performance: 'performance', 'harness-completion': 'harness' })) ledger.plan(id, group);
for (const role of ['member', 'admin']) ledger.plan(`login:${role}`, 'authentication');
for (const r of routes) for (const vp of config.viewports) for (const check of pageChecks) ledger.plan(`${pageId(r, vp)}:${check}`, check);
for (const route of ['/', '/sites/:siteSlug', '/events/:eventSlug', '/gallery']) ledger.plan(`reduced:${route}`, 'motion');
for (const route of ['/contact', '/login', '/admin/sites/new']) {
  ledger.plan(`keyboard:${route}`, 'interaction'); ledger.plan(`states:${route}`, 'contrast');
}
for (const route of ['/contact', '/register', '/account']) ledger.plan(`form:${route}`, 'validation');
for (const review of requirements.reviews) ledger.plan(`review:${review.id}`, 'human-review');
ledger.flush();
let browser;
const contexts = new Map();
process.once('SIGINT', async () => {
  ledger.set('harness-completion', 'ERROR', { message: 'Audit interrupted; unexecuted checks remain SKIP' });
  await browser?.close();
  process.exit(2);
});

async function contextFor(role) {
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  context.setDefaultTimeout(10000); context.setDefaultNavigationTimeout(30000);
  await context.route('**/*', async route => {
    const request = route.request();
    if (!allowsAuditRequest(request.method(), request.url(), [new URL(web).origin, new URL(api).origin])) {
      await route.abort('blockedbyclient'); return;
    }
    await route.continue();
  });
  contexts.set(role, context);
  return context;
}

async function signIn(role) {
  const prefix = 'AUDIT_' + role.toUpperCase();
  const email = process.env[prefix + '_EMAIL'], password = process.env[prefix + '_PASSWORD'];
  if (!email || !password) return { status: 'SKIP', evidence: { reason: 'Missing audit credentials', role } };
  const context = await contextFor(role), page = await context.newPage();
  try {
    if (role === 'member') {
      await navigate(page, `${web}/login`);
      const response = await context.request.post(`${web}/backend/api/v1/auth/login`, { data: {
        email, password
      } });
      if (!response.ok()) throw new Error(`Member login HTTP ${response.status()}`);
      await navigate(page, `${web}/account`);
      await page.locator('[name="subject"]').waitFor();
    } else {
      await navigate(page, `${api}/auth/login`);
      await page.locator('[name="email"]').fill(email);
      await page.locator('[name="password"]').fill(password);
      await Promise.all([page.waitForURL(url => url.pathname === '/admin'), page.locator('button[type="submit"]').click()]);
      await page.locator('h1').waitFor();
    }
    return { status: 'PASS', evidence: { role, path: new URL(page.url()).pathname } };
  } finally { await page.close(); }
}

async function main() {
  await ledger.run('brand-sync', () => config.visual.enforceBrandFolderSha256Sync ? brandSync(root) : ({ status: 'SKIP', evidence: { reason: 'Disabled by configuration' } }));
  await ledger.run('token-parity', () => tokenParity(root));
  await ledger.run('palette', () => config.visual.enforceTokenHexParityInSvgAndOg ? paletteParity(root) : ({ status: 'SKIP' }));
  await ledger.run('backend-contracts', () => config.functional.requireIsolatedBackendEvidence ? backendEvidence(option('--backend-trx'), config, root) : ({ status: 'SKIP' }));
  await ledger.run('frontend-tests', () => frontendEvidence(option('--frontend-junit'), root));
  await ledger.run('content-contract', () => contentContract(api));
  const sample = ledger.results.get('content-contract').evidence?.sample;
  const resolveRoute = route => route.replace(/:(siteId|siteSlug|eventId|eventSlug)/g, (_, key) => {
    if (!sample?.[key]) throw new Error(`Missing content fixture: ${key}`); return encodeURIComponent(sample[key]);
  });
  for (const review of requirements.reviews) await ledger.run(`review:${review.id}`, () => reviewEvidence(option('--reviews'), review.id, sourceHash));
  await ledger.run('browser', async () => {
    const executablePath = process.env.CHROME_PATH ?? ['C:/Program Files/Google/Chrome/Application/chrome.exe',
      'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'].find(p => fs.existsSync(p));
    browser = await chromium.launch(executablePath ? { executablePath } : {});
    ledger.metadata.browser = browser.version();
    return { status: 'PASS', evidence: { version: browser.version() } };
  });
  if (!browser) return;
  await contextFor('public'); await contextFor('auth');
  for (const role of ['member', 'admin']) await ledger.run(`login:${role}`, () => signIn(role));
  const jobs = routes.flatMap(r => config.viewports.map(vp => ({ r, vp })));
  let completedPages = 0;
  async function worker() {
    while (jobs.length) {
      const { r, vp } = jobs.shift();
    if (['member', 'admin'].includes(r.role) && ledger.results.get(`login:${r.role}`).status !== 'PASS') continue;
      const id = pageId(r, vp), page = await contexts.get(r.role).newPage();
      const errors = [];
      page.on('pageerror', e => errors.push({ type: 'pageerror', message: e.message }));
      page.on('console', e => {
        if (e.type() !== 'error') return;
        const expected404 = r.expectedStatus === 404 && e.location().url === web + r.route
          && e.text().startsWith('Failed to load resource: the server responded with a status of 404');
        if (!expected404) errors.push({ type: 'console', message: e.text() });
      });
      page.on('requestfailed', request => { if (!request.failure()?.errorText.includes('ERR_ABORTED')) errors.push({ type: 'network', url: request.url(), failure: request.failure() }); });
      page.on('response', response => { if (response.status() >= 400 && !(r.expectedStatus === 404 && response.request().isNavigationRequest())) errors.push({ type: 'http', url: response.url(), status: response.status() }); });
      try {
        await ledger.run(`${id}:load`, async () => {
          await page.setViewportSize({ width: vp.width, height: vp.height });
          const url = `${['admin', 'auth'].includes(r.role) ? api : web}${resolveRoute(r.route)}`;
          const destination = r.route === '/about' && sample?.aboutSlug ? '/about/' + sample.aboutSlug : undefined;
          await navigate(page, url, r.expectedStatus ?? 200, destination);
          if (r.route === '/account') await page.locator('[name="subject"]').waitFor();
          return { status: 'PASS', evidence: { url, viewport: vp } };
        });
        if (ledger.results.get(`${id}:load`).status !== 'PASS') continue;
        await revealContent(page);
        await ledger.run(`${id}:a11y`, () => accessibility(page, config.a11y));
        await ledger.run(`${id}:layout`, () => layout(page, config.layout));
        await ledger.run(`${id}:visual`, () => visualLanguage(page, config.visualLanguage));
        await ledger.run(`${id}:fonts`, () => renderedFonts(page, config.visualLanguage));
        await ledger.run(`${id}:capture`, async () => ({ status: 'PASS', evidence: { file: await screenshot(page, output, id) } }));
        ledger.set(`${id}:runtime`, errors.length ? 'FAIL' : 'PASS', { errors });
      } finally { await page.close(); completedPages++; if (completedPages % 10 === 0) console.error(`Measured ${completedPages}/${routes.length * config.viewports.length} page/viewport cases`); }
    }
  }
  await Promise.all([worker(), worker()]);
  const page = await contexts.get('public').newPage();
  try {
    await ledger.run('navigation', async () => { await navigate(page, web + '/'); return navigationContract(page); });
    await ledger.run('mobile-menu', () => mobileMenu(page, web + '/', config.layout));
    await ledger.run('refused-contact', () => refusedContact(page, web + '/contact'));
    await ledger.run('empty-search', () => emptySearch(page, web));
    await ledger.run('motion-geometry', () => motionGeometry(page, root, web, config.visual.minBrandSvgIoU, output));
    for (const route of ['/', '/sites/:siteSlug', '/events/:eventSlug', '/gallery']) await ledger.run(`reduced:${route}`, () => config.visual.requireReducedMotionChecks ? reducedMotion(page, web + resolveRoute(route)) : ({ status: 'SKIP' }));
  } finally { await page.close(); }
  for (const route of ['/contact', '/login', '/admin/sites/new']) {
    if (route.startsWith('/admin') && ledger.results.get('login:admin').status !== 'PASS') continue;
    const page = await contexts.get(route.startsWith('/admin') ? 'admin' : 'public').newPage();
    try {
      const url = (route.startsWith('/admin') ? api : web) + route;
      await ledger.run(`keyboard:${route}`, async () => { await navigate(page, url); return keyboard(page, config.visualLanguage); });
      await ledger.run(`states:${route}`, () => contrastStates(page, url));
    } finally { await page.close(); }
  }
  for (const route of ['/contact', '/register', '/account']) {
    if (route === '/account' && ledger.results.get('login:member').status !== 'PASS') continue;
    const page = await contexts.get(route === '/account' ? 'member' : 'public').newPage();
    try {
      await ledger.run(`form:${route}`, async () => {
        await navigate(page, web + route);
        if (route === '/account') await page.locator('[name="subject"]').waitFor();
        return formParity(page, fields.filter(c => c.page === route));
      });
    }
    finally { await page.close(); }
  }
  await ledger.run('performance', () => performanceSamples(browser, web + '/', config.performance));
  ledger.set('harness-completion', 'PASS', { reason: 'All scheduled groups reached; individual SKIP/ERROR still block acceptance' });
}

try { await main(); }
catch (error) { ledger.set('harness-completion', 'ERROR', { message: error.message, stack: error.stack }); }
finally {
  try { await browser?.close(); } catch (error) { ledger.set('harness-completion', 'ERROR', { message: error.message }); }
  if (sourceDigest(root) !== sourceHash) ledger.set('harness-completion', 'ERROR', { message: 'Source changed during audit; rerun against a stable build' });
  ledger.flush();
  const summary = ledger.summary();
  console.log(JSON.stringify({ status: summary.status, counts: summary.counts, coverage: summary.coverage, report: ledger.file }, null, 2));
  process.exitCode = ledger.exitCode();
}
