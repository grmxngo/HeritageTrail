import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import ts from 'typescript';

const source = readFileSync(new URL('../src/features/events/lib/event-status.ts', import.meta.url), 'utf8');
const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.ESNext } });
const { eventStatus } = await import('data:text/javascript;base64,' + Buffer.from(outputText).toString('base64'));
const event = { startDate: '2026-12-03T09:00:00Z', endDate: '2026-12-03T11:00:00Z' };

test('the programme is upcoming before its start', () => {
  assert.equal(eventStatus(event, Date.parse('2026-12-03T08:59:59Z')), 'upcoming');
});
test('the start boundary and a programme in progress do not enter the archive', () => {
  for (const time of ['2026-12-03T09:00:00Z', '2026-12-03T10:59:59Z']) {
    assert.equal(eventStatus(event, Date.parse(time)), 'ongoing');
  }
});
test('the end boundary and completed programmes enter the archive', () => {
  for (const time of ['2026-12-03T11:00:00Z', '2026-12-04T00:00:00Z']) {
    assert.equal(eventStatus(event, Date.parse(time)), 'past');
  }
});
test('offset timestamps describe the same programme state', () => {
  const local = { startDate: '2026-12-03T16:00:00+07:00', endDate: '2026-12-03T18:00:00+07:00' };
  assert.equal(eventStatus(local, Date.parse('2026-12-03T10:00:00Z')), 'ongoing');
});
