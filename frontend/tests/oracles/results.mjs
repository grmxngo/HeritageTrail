import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';

export function walk(dir) {
  if (!fs.existsSync(dir)) return [];
  return fs.readdirSync(dir, { withFileTypes: true }).flatMap(entry => {
    if (['node_modules', '.next', '.git', 'bin', 'obj', 'TestResults'].includes(entry.name)) return [];
    const name = path.join(dir, entry.name);
    return entry.isDirectory() ? walk(name) : [name];
  }).sort();
}

export const digest = bytes => crypto.createHash('sha256').update(bytes).digest('hex');

export class AuditFailure extends Error {
  constructor(message) { super(message); this.name = 'AuditFailure'; }
}

export function sourceDigest(root) {
  const hash = crypto.createHash('sha256');
  for (const dir of ['frontend', 'backend', 'shared', 'docker']) {
    for (const file of walk(path.join(root, dir))) {
      if (/\.env(?:\.|$)|tsbuildinfo$|next-env\.d\.ts$/.test(file)) continue;
      hash.update(path.relative(root, file).replaceAll('\\', '/'));
      hash.update(fs.readFileSync(file));
    }
  }
  return hash.digest('hex');
}

export class Ledger {
  constructor(file, metadata = {}) { this.file = file; this.metadata = metadata; this.results = new Map(); }
  plan(id, group, required = true) {
    if (this.results.has(id)) throw new Error(`Duplicate check: ${id}`);
    this.results.set(id, { id, group, required, status: 'SKIP', reason: 'Not executed' });
  }
  set(id, status, evidence = {}) {
    if (!this.results.has(id)) throw new Error(`Unplanned check: ${id}`);
    if (!['PASS', 'FAIL', 'SKIP', 'ERROR'].includes(status)) throw new Error(`Invalid status: ${status}`);
    Object.assign(this.results.get(id), { status, reason: undefined, evidence });
    this.flush();
  }
  async run(id, fn) {
    try {
      const value = await fn();
      if (!value || !value.status) throw new Error('Check returned no explicit status');
      this.set(id, value.status, value.evidence ?? {});
    } catch (error) { this.set(id, error instanceof AuditFailure ? 'FAIL' : 'ERROR', { message: error.message }); }
  }
  summary() {
    const results = [...this.results.values()];
    const counts = Object.fromEntries(['PASS', 'FAIL', 'SKIP', 'ERROR'].map(s => [s, results.filter(r => r.status === s).length]));
    const required = results.filter(r => r.required);
    const status = required.some(r => r.status === 'ERROR') ? 'ERROR'
      : required.some(r => r.status === 'FAIL') ? 'FAIL'
      : required.some(r => r.status === 'SKIP') || !required.length ? 'SKIP' : 'PASS';
    return { ...this.metadata, updatedAt: new Date().toISOString(), status, counts,
      coverage: { planned: results.length, executed: results.length - counts.SKIP }, results };
  }
  flush() {
    fs.mkdirSync(path.dirname(this.file), { recursive: true });
    const temp = this.file + '.tmp';
    fs.writeFileSync(temp, JSON.stringify(this.summary(), null, 2));
    fs.renameSync(temp, this.file);
  }
  exitCode() { return { PASS: 0, FAIL: 1, ERROR: 2, SKIP: 3 }[this.summary().status]; }
}

export const outcome = issues => ({ status: issues.length ? 'FAIL' : 'PASS', evidence: { issues } });

export function reviewEvidence(file, id, sourceHash) {
  if (!file) return { status: 'SKIP', evidence: { reason: 'Human review required; no review evidence supplied' } };
  const document = JSON.parse(fs.readFileSync(file, 'utf8'));
  const item = document.reviews?.[id];
  if (document.sourceHash !== sourceHash || !item?.reviewer || !item?.rationale || !item?.evidence?.length ||
      !['PASS', 'FAIL'].includes(item.status) || !Number.isFinite(Date.parse(item.reviewedAt))) {
    return { status: 'SKIP', evidence: { reason: 'Missing, stale or incomplete review', sourceHash } };
  }
  return { status: item.status, evidence: item };
}
