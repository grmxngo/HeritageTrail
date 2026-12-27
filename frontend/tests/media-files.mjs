import { globSync } from 'node:fs';

export const files = globSync('**/*.{jpg,webp,webm}', { cwd: new URL('../../docker/media/', import.meta.url) })
  .map(file => '/' + file.replaceAll('\\', '/')).sort();
