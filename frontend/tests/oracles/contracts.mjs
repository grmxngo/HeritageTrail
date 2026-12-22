import fs from 'node:fs';
import path from 'node:path';
import { digest, outcome, walk } from './results.mjs';

export function allowsAuditRequest(method, url, origins) {
  if (['GET', 'HEAD', 'OPTIONS'].includes(method)) return true;
  const target = new URL(url);
  return method === 'POST' && origins.includes(target.origin) &&
    ['/auth/login', '/api/v1/auth/login', '/api/v1/auth/logout', '/backend/api/v1/auth/login', '/backend/api/v1/auth/logout'].includes(target.pathname);
}

async function jsonGet(url) {
  const response = await fetch(url, { signal: AbortSignal.timeout(10000) });
  if (!response.ok) throw new Error(`${url}: HTTP ${response.status}`);
  return response.json();
}

// Catch the exact public text written by the integration test. IDs in URLs and
// media names, and ordinary editorial words such as "fixture", are legitimate.
export function isStackFixture(text) {
  return /^(?:Updated by the organisation )?[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}$/i.test(text?.trim());
}

export async function allSites(api) {
  const items = [];
  for (let page = 1; ; page++) {
    const result = await jsonGet(api + '/api/v1/sites?pageSize=50&page=' + page);
    items.push(...result.items);
    if (items.length === result.total) return items;
    if (!result.items.length || items.length > result.total) throw new Error('Inconsistent site pagination');
  }
}

export async function contentContract(api) {
  const [sites, eventPage, gallery, about] = await Promise.all([
    allSites(api), jsonGet(api + '/api/v1/events?all=true'), jsonGet(api + '/api/v1/gallery'), jsonGet(api + '/api/v1/about'),
  ]);
  const events = eventPage.items;
  if (![sites, events, gallery, about].every(Array.isArray)) throw new Error('Unexpected content API response shape');
  const issues = [];
  for (const [name, list] of Object.entries({ sites, events, gallery, about })) if (!list.length) issues.push({ resource: name, reason: 'No content to assess' });
  const site = sites.find(s => !s.isAssociated) ?? sites[0], event = events[0];
  if (!site?.slug || !event?.slug) throw new Error('Missing representative site/programme');
  for (const item of sites) {
    const detail = await jsonGet(`${api}/api/v1/sites/${item.slug}`);
    for (const field of ['name', 'location', 'historicalBackground', 'architectureSignificance', 'culturalBackground', 'images']) {
      if (!detail[field]?.length) issues.push({ resource: item.slug, field, reason: 'Required heritage content missing' });
    }
  }
  for (const site of sites) {
    if (!site.coverImage || !site.images?.includes(site.coverImage))
      issues.push({ resource: site.slug, reason: 'Cover missing from the published photographs' });
  }
  for (const event of events) {
    if (!event.venue?.trim() || !event.description?.trim() || !event.itinerary?.some(step => step.trim()))
      issues.push({ resource: event.slug, reason: 'Programme missing venue, description or itinerary' });
    const close = Date.parse(event.registrationClosesAt);
    const start = Date.parse(event.startDate);
    if (!(Date.parse(event.endDate) > start) || close !== Date.parse(event.meetingDate ?? event.startDate) ||
        (event.meetingDate && close >= start))
      issues.push({ resource: event.slug, reason: 'Inconsistent programme times' });
  }
  for (const page of about) {
    const detail = await jsonGet(`${api}/api/v1/about/${page.slug}`);
    if (isStackFixture(detail.content)) issues.push({ resource: page.slug, reason: 'Test content in About' });
  }
  for (const photo of gallery) {
    if (!photo.refId && photo.refUrl) issues.push({ gallery: photo.id, reason: 'Unlinked photo has a destination' });
    if (isStackFixture(photo.caption)) issues.push({ resource: photo.id, reason: 'Test caption in Gallery' });
  }
  for (const g of gallery.filter(g => g.refId)) {
    const target = (g.refType === 'event' ? events : sites).find(x => x.id === g.refId);
    const expected = target ? `/${g.refType === 'event' ? 'events' : 'sites'}/${target.slug}` : null;
    if (!expected || g.refUrl !== expected) issues.push({ gallery: g.id, refId: g.refId, expected, actual: g.refUrl });
  }
  return { ...outcome(issues), evidence: { issues, counts: { sites: sites.length, events: events.length, gallery: gallery.length, galleryReferencesChecked: gallery.filter(g => g.refId).length, about: about.length },
    sample: { aboutSlug: about[0]?.slug, siteId: site.id, siteSlug: site.slug, eventId: event.id, eventSlug: event.slug } } };
}

export function backendEvidence(file, cfg, root) {
  if (!file) return { status: 'SKIP', evidence: { reason: 'Run the isolated backend suite and supply --backend-trx <file>' } };
  const text = fs.readFileSync(file, 'utf8');
  const tests = [...text.matchAll(/<UnitTestResult\b([^>]+)>?/g)].map(m => Object.fromEntries([...m[1].matchAll(/(\w+)="([^"]*)"/g)].map(x => [x[1], x[2]])));
  const sourceFiles = [...walk(path.join(root, 'backend')).filter(f => /\.(cs|csproj)$/.test(f)), path.join(root, 'shared/contracts/fields.json')];
  if (sourceFiles.some(f => fs.statSync(file).mtimeMs < fs.statSync(f).mtimeMs)) return { status: 'SKIP', evidence: { reason: 'Backend evidence predates backend source or contract registry' } };
  const missing = cfg.requiredBackendCases.filter(name => !tests.some(t => t.testName?.includes(name)));
  const failed = tests.filter(t => t.outcome !== 'Passed');
  return { status: !tests.length || missing.length ? 'SKIP' : failed.length ? 'FAIL' : 'PASS',
    evidence: { file: path.resolve(file), sha256: digest(text), tests: tests.length, missing, failed,
      scope: 'Isolated backend HTTP/data tests; Email/S3 deployment is a separate evidence gate' } };
}

export function frontendEvidence(file, root) {
  if (!file) return { status: 'SKIP', evidence: { reason: 'Run node --test --test-reporter=junit tests/*.test.mjs and supply --frontend-junit <file>' } };
  const text = fs.readFileSync(file, 'utf8');
  const tests = [...text.matchAll(/<testcase\b/g)].length;
  const failures = [...text.matchAll(/<(failure|error)\b/g)].length;
  const skipped = [...text.matchAll(/<skipped\b/g)].length;
  const sourceFiles = walk(path.join(root, 'frontend')).filter(f => /\.(mjs|ts|tsx|json)$/.test(f));
  const stale = sourceFiles.some(f => fs.statSync(file).mtimeMs < fs.statSync(f).mtimeMs);
  return { status: !tests || skipped || stale ? 'SKIP' : failures ? 'FAIL' : 'PASS', evidence: { file: path.resolve(file), sha256: digest(text), tests, failures, skipped, stale } };
}

export async function formParity(page, cfg) {
  const issues = [], measured = [];
  for (const contract of cfg) {
    const field = page.locator(`[name="${contract.field}"]`);
    if (await field.count() !== 1) { issues.push({ ...contract, reason: 'Expected exactly one rendered field' }); continue; }
    const max = await field.getAttribute('maxlength');
    measured.push({ ...contract, renderedMax: max });
    if (Number(max) !== contract.max) issues.push({ ...contract, renderedMax: max });
  }
  return { ...outcome(issues), evidence: { issues, measured, serverProof: 'Required isolated N-1/N/N+1 backend contract tests use this same registry' } };
}
