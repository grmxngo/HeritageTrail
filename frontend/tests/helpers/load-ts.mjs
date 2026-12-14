// Shared test loader: transpiles TypeScript modules in memory with shared JSON contract inlining.
import { readFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import ts from 'typescript';

const testsDir = dirname(dirname(fileURLToPath(import.meta.url)));
const frontendDir = resolve(testsDir, '..');
const repoRoot = resolve(frontendDir, '..');

function readContractJson(fileName) {
  return readFileSync(resolve(repoRoot, 'shared/contracts', fileName), 'utf8').trim();
}

function inlineContracts(source) {
  let code = source;

  // Inline direct relative imports of shared/contracts/*.json
  code = code.replace(
    /import\s+([A-Za-z_$][\w$]*)\s+from\s+['"][^'"]*shared\/contracts\/([a-z0-9-]+\.json)['"];?/gi,
    (_, ident, file) => `const ${ident} = ${readContractJson(file)};`,
  );

  // Inline "@/lib/domain-contracts" named imports
  code = code.replace(
    /import\s*\{([^}]+)\}\s*from\s*['"]@\/lib\/domain-contracts['"];?/g,
    (_, bindings) => {
      const domainSource = inlineContracts(
        readFileSync(resolve(frontendDir, 'src/lib/domain-contracts.ts'), 'utf8'),
      );
      const cleaned = domainSource.replace(/export\s+const\s+/g, 'const ');
      return `const {${bindings}} = (() => {\n${cleaned}\nreturn { AUTH_COOKIE_NAME, USER_ROLES, QUERY_STATUSES, MAIL_DELIVERY, MEDIA_PREFIXES, PROGRAMME_TYPE_DEFS };\n})();`;
    },
  );

  return code;
}

export async function loadTsModule(relativeToTestsPath) {
  const fullPath = resolve(testsDir, relativeToTestsPath);
  const source = inlineContracts(readFileSync(fullPath, 'utf8'));
  const { outputText } = ts.transpileModule(source, {
    compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 },
  });
  return import('data:text/javascript;base64,' + Buffer.from(outputText).toString('base64'));
}
