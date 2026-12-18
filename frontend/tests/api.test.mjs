import test from 'node:test';
import assert from 'node:assert/strict';

test('the directory keeps filters across 50-site pages and loads the final partial page', async t => {
  const calls = [];
  t.mock.method(globalThis, 'fetch', async url => {
    const { searchParams } = new URL(url);
    const page = Number(searchParams.get('page'));
    calls.push([page, searchParams.get('pageSize'), searchParams.get('category')]);
    const items = Array.from({ length: page === 3 ? 1 : 50 }, (_, i) => ({ id: (page - 1) * 50 + i }));
    return Response.json({ total: 101, page, pageSize: 50, items });
  });
  const { fetchAllSites } = await import('../src/lib/api/index.ts');
  const result = await fetchAllSites('category=Temples&page=9');
  assert.deepEqual(calls, [1, 2, 3].map(page => [page, '50', 'Temples']));
  assert.deepEqual(result.items.map(item => item.id), Array.from({ length: 101 }, (_, i) => i));
});
