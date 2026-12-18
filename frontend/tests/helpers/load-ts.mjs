import { build } from 'esbuild';
import { fileURLToPath } from 'node:url';

export async function loadTsModule(relativeToTestsPath) {
  const tests = new URL('../', import.meta.url);
  const { outputFiles } = await build({
    entryPoints: [fileURLToPath(new URL(relativeToTestsPath, tests))],
    bundle: true, write: false, platform: 'node', format: 'esm',
  });
  return import('data:text/javascript;base64,' + Buffer.from(outputFiles[0].contents).toString('base64'));
}
