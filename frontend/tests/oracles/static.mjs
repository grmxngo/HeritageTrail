import fs from 'node:fs';
import path from 'node:path';
import postcss from 'postcss';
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
  const css = fs.readFileSync(path.join(root, 'shared/brand/tokens.css'), 'utf8');
  const names = new Set(), issues = [];
  postcss.parse(css).walkRules(':root', rule => rule.walkDecls(/^--/, d => {
    if (names.has(d.prop)) issues.push({ key: d.prop, reason: 'Duplicate token' });
    names.add(d.prop);
  }));
  for (const key of ['--ink', '--font-body', '--motion-fast', '--max-width']) {
    if (!names.has(key)) issues.push({ key, reason: 'Missing token' });
  }
  const globals = fs.readFileSync(path.join(root, 'frontend/app/globals.css'), 'utf8');
  if (!globals.includes('../../shared/brand/tokens.css')) issues.push({ reason: 'Missing shared stylesheet' });
  return { ...outcome(issues), evidence: { issues, compared: names.size } };
}

export function paletteParity(root) {
  const tokens = fs.readFileSync(path.join(root, 'shared/brand/tokens.css'), 'utf8');
  const canonical = new Set((tokens.match(/#[0-9a-f]{6}\b/gi) ?? []).map(v => v.toLowerCase()));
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
