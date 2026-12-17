import test from 'node:test';
import assert from 'node:assert/strict';
import { loadTsModule } from './helpers/load-ts.mjs';

const { eventStatus, groupProgrammes, programmeHighlights, untilStart } = await loadTsModule('../src/features/events/lib/event-status.ts');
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


test('interest and home highlights agree at the start and end boundaries', () => {
  const start = Date.parse(event.startDate);
  assert.equal(untilStart(event.startDate, start), 0);
  assert.equal(programmeHighlights([event], start - 1)[0].status, 'upcoming');
  assert.equal(programmeHighlights([event], start)[0].status, 'ongoing');
  assert.equal(programmeHighlights([event], Date.parse(event.endDate))[0].status, 'past');
});

test('home reserves space for the latest past visit and fills empty slots without repeats', () => {
  const now = Date.parse(event.startDate);
  const at = hours => ({
    startDate: new Date(now + hours * 3600000).toISOString(),
    endDate: new Date(now + (hours + 1) * 3600000).toISOString(),
  });
  const [old, recent, next, later] = [-3, -1, 1, 3].map(at);
  const pick = items => programmeHighlights(items, now).map(entry => entry.event);
  assert.deepEqual(pick([later, next, old, recent, event]), [event, next, recent]);
  assert.deepEqual(pick([next, old, recent]), [next, recent, old]);
  assert.deepEqual(pick([later, next, event]), [event, next, later]);
  assert.deepEqual(pick([]), []);
});
