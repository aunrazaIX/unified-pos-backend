// Read-only comparison; never executes frontend services or acceptance runners.
// Node 24+, no package installation required.
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { stripTypeScriptTypes } from 'node:module';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('../', import.meta.url));
const frontend = resolve(process.argv[2] ?? resolve(root, '../unified-pos-frontend'));
const snapshot = resolve(process.argv[3] ?? resolve(root, 'docs/openapi.json'));
const source = await readFile(resolve(frontend, 'src/features/api/routes.ts'), 'utf8');
const javascript = stripTypeScriptTypes(`${source}\nexport const auditRoutes = routes;`);
const { auditRoutes, isAllowedBackendRoute } = await import(
  `data:text/javascript;base64,${Buffer.from(javascript).toString('base64')}`
);
const document = JSON.parse(await readFile(snapshot, 'utf8'));
const uuid = '123e4567-e89b-12d3-a456-426614174000';
const methods = new Set(['get', 'post', 'put', 'delete', 'patch']);
const operations = Object.entries(document.paths).flatMap(([path, value]) => {
  const kinds = path.includes('/inspection/')
    ? ['categories', 'stock', 'customers', 'shifts', 'carts', 'sales', 'refunds', 'day-closes', 'audits', 'operations', 'outbox']
    : path.includes('/records/') ? ['organization', 'store', 'register', 'user'] : [''];
  return Object.keys(value).filter(method => methods.has(method)).flatMap(method => kinds.map(kind => ({
    path,
    method: method.toUpperCase(),
    concrete: path.replace('/api/v1/', '').replaceAll('{kind}', kind)
      .replaceAll('{code}', 'ABC123').replace(/\{[^}]+\}/g, uuid),
  })));
});
const checks = auditRoutes.flatMap(([pattern, allowedMethods]) => [...allowedMethods].map(method => ({
  pattern: pattern.source,
  method,
  matches: [...new Set(operations.filter(operation => operation.method === method && pattern.test(operation.concrete)).map(operation => operation.path))],
})));
const missing = checks.filter(check => check.matches.length === 0);
const supported = [...new Set(operations.filter(operation => isAllowedBackendRoute(operation.method, operation.concrete))
  .map(operation => `${operation.method} ${operation.path}`))];
const authentication = ['login', 'refresh', 'logout'].map(action => ({
  path: `/api/v1/auth/${action}`,
  present: !!document.paths[`/api/v1/auth/${action}`]?.post,
}));
const report = {
  allowlistPatterns: auditRoutes.length,
  patternMethodPairs: checks.length,
  missing,
  backendSupportedOperations: supported.length,
  supported,
  categoryAllowlisted: isAllowedBackendRoute('GET', `alpha/organizations/${uuid}/categories`),
  authentication,
};
console.log(JSON.stringify(report, null, 2));
assert.deepEqual(missing, [], 'A frontend allowlist method/pattern has no backend operation');
assert(authentication.every(operation => operation.present), 'A session endpoint is missing');
// Category integration is pending in the frontend; its absence is reported, not hidden.
assert(document.paths['/api/v1/alpha/organizations/{organizationId}/categories']?.get, 'Category API is missing');
