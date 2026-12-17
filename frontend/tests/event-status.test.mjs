import test from 'node:test';
import assert from 'node:assert/strict';
import { loadTsModule } from './helpers/load-ts.mjs';

const { eventStatus, groupProgrammes } = await loadTsModule('../src/features/events/lib/event-status.ts');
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

test('groups each programme once and leaves the source list in its original order', () => {
  const day = '2026-12-03T';
  const at = (from, to) => ({ startDate: day + from + ':00Z', endDate: day + to + ':00Z' });
  const later = at('14:00', '16:00');
  const next = at('12:00', '13:00');
  const recent = at('06:00', '09:00');
  const older = at('07:00', '08:00');
  const input = [later, older, event, next, recent];
  const groups = groupProgrammes(input, Date.parse(event.startDate));
  assert.deepEqual(groups, { ongoing: [event], upcoming: [next, later], past: [recent, older] });
  assert.deepEqual(input, [later, older, event, next, recent]);
});
