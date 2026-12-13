import fs from 'node:fs';
import path from 'node:path';
import postcss from 'postcss';
import { flattenTokens } from '../../build/tokens.mjs';
import { walk, digest, outcome } from './results.mjs';

export function brandSync(root) {
  const canonical = path.join(root, 'shared/brand');
  const mirror = path.join(root, 'frontend/public/brand');
  const issues = [];
  const left = walk(canonical).map(f => path.relative(canonical, f));
  const right = walk(mirror).map(f => path.relative(mirror, f));
  for (const rel of new Set([...left, ...right])) {
    const a = path.join(canonical, rel), b = path.join(mirror, rel);
    if (!fs.existsSync(a) || !fs.existsSync(b)) issues.push({ file: rel, reason: 'Missing canonical or deployed asset' });
    else if (digest(fs.readFileSync(a)) !== digest(fs.readFileSync(b))) issues.push({ file: rel, reason: 'Content differs' });
  }
  if (!left.length) issues.push({ reason: 'No canonical assets found' });
  return { ...outcome(issues), evidence: { issues, compared: left.length } };
}

export function tokenParity(root) {
  const tokens = JSON.parse(fs.readFileSync(path.join(root, 'shared/design/tokens.json')));
  const expected = flattenTokens(tokens), actual = {};
  const file = path.join(root, 'frontend/src/styles/tokens.generated.css');
  const parsed = postcss.parse(fs.readFileSync(file, 'utf8'), { from: file });
  parsed.walkRules(':root', rule => rule.walkDecls(/^--/, d => { actual[d.prop] = d.value; }));
  const normalize = value => value.replace(/\s+/g, '').toLowerCase();
  const issues = Object.entries(expected).filter(([key, value]) => !actual[key] || normalize(value) !== normalize(actual[key]))
    .map(([key, expected]) => ({ key, expected, actual: actual[key] ?? null }));
  for (const key of Object.keys(actual)) if (!(key in expected)) issues.push({ key, reason: 'Unexpected variable' });
  return { ...outcome(issues), evidence: { issues, compared: Object.keys(expected).length } };
}

export function paletteParity(root) {
  const tokens = JSON.parse(fs.readFileSync(path.join(root, 'shared/design/tokens.json')));
  const canonical = new Set((JSON.stringify(tokens).match(/#[0-9a-f]{6}\b/gi) ?? []).map(v => v.toLowerCase()));
  const targets = [...walk(path.join(root, 'shared/brand')).filter(f => f.endsWith('.svg')),
    ...['opengraph-image.tsx', 'icon.tsx', 'apple-icon.tsx'].map(f => path.join(root, 'frontend/app', f))];
  const issues = [];
  for (const file of targets) {
    if (!fs.existsSync(file)) { issues.push({ file, reason: 'Missing configured asset' }); continue; }
    for (const hex of new Set(fs.readFileSync(file, 'utf8').match(/#[0-9a-f]{6}\b/gi) ?? [])) {
      if (!canonical.has(hex.toLowerCase())) issues.push({ file: path.relative(root, file), hex });
    }
  }
  return outcome(issues);
}
