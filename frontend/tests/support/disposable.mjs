import { execFileSync } from 'node:child_process';

// A flag alone cannot prove which database a browser is about to change.
export function disposable(env = process.env) {
  const project = env.COMPOSE_PROJECT_NAME;
  const offset = Number(env.HT_TEST_PORT_OFFSET);
  const local = port => 'http://127.0.0.1:' + (port + offset);
  if (env.HT_DISPOSABLE_STACK !== '1' || !/^hte2e[a-f0-9]{32}$/.test(project) ||
      !Number.isInteger(offset) || offset < 1 || offset > 56334 ||
      env.AUDIT_WEB_URL !== local(3200) || env.HT_PUBLIC_URL !== env.AUDIT_WEB_URL) {
    throw Error('Unsafe test target. Start with node frontend/tests/run-roles.mjs');
  }
  for (const [service, internal, port] of [['web', 3000, 3200], ['api', 8080, 5382], ['storage', 9000, 9200]]) {
    const binding = execFileSync('docker', ['compose', '-p', project, 'port', service, String(internal)],
      { encoding: 'utf8', env }).trim();
    if ('http://' + binding !== local(port)) throw Error('Unexpected test binding for ' + service);
  }
  return { web: env.AUDIT_WEB_URL, local };
}
