import { cpSync, mkdirSync, readdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const frontend = resolve(import.meta.dirname, '..');
const shared = resolve(frontend, '../shared');
const source = join(shared, 'brand');
const publicBrand = join(frontend, 'public/brand');

// Fail closed on stray public files. Never delete a designer's unrecognised asset.
mkdirSync(publicBrand, { recursive: true });
const allowed = new Set(readdirSync(source, { recursive: true }));
for (const name of readdirSync(publicBrand, { recursive: true })) {
  if (!allowed.has(name)) throw new Error(`Unexpected public/brand/${name}. Keep brand sources in shared/brand.`);
}
cpSync(source, publicBrand, { recursive: true });
