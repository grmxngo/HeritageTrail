import test from 'node:test';
import assert from 'node:assert/strict';

import { eventStatus, groupEvents, eventHighlights, untilStart } from '../src/features/events/lib/event-status.ts';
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
test('a programme its coordinator has finished is past before the scheduled end', () => {
  const now = Date.parse('2026-12-03T10:00:00Z');
  assert.equal(eventStatus({ ...event, finished: true }, now), 'past');
  assert.equal(eventStatus({ ...event, finished: false }, now), 'ongoing');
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
  const groups = groupEvents(input, Date.parse(event.startDate));
  assert.deepEqual(groups, { ongoing: [event], upcoming: [next, later], cancelled: [], past: [recent, older] });
  assert.deepEqual(input, [later, older, event, next, recent]);
});


test('a cancelled programme is neither coming nor held, whatever its time', () => {
  const cancelled = { ...event, cancelled: true };
  for (const now of [0, Date.parse(event.startDate), Date.parse(event.endDate) + 1]) {
    assert.deepEqual(groupEvents([cancelled], now), { ongoing: [], upcoming: [], cancelled: [cancelled], past: [] });
    assert.deepEqual(eventHighlights(groupEvents([cancelled], now)), []);
  }
});

test('home changes status at the exact start and end', () => {
  const start = Date.parse(event.startDate);
  const end = Date.parse(event.endDate);
  const status = now => eventHighlights(groupEvents([event], now))[0].status;
  assert.equal(untilStart(event.startDate, start), 0);
  assert.equal(status(start - 1), 'upcoming');
  assert.equal(status(start), 'ongoing');
  assert.equal(status(end - 1), 'ongoing');
  assert.equal(status(end), 'past');
});

const now = Date.parse(event.startDate);
const at = (from, to = from + 1) => ({
  startDate: new Date(now + from * 3600000).toISOString(),
  endDate: new Date(now + to * 3600000).toISOString(),
});
const pick = items => eventHighlights(groupEvents(items, now)).map(entry => entry.event);

test('home leads with the nearest dates and keeps a live slot in a busy week', () => {
  const upcoming = Array.from({ length: 8 }, (_, i) => at(i + 1));
  const live = at(-1, 1);
  const input = [...upcoming].reverse();
  assert.deepEqual(pick([...input, at(-1)]), upcoming.slice(0, 3));
  assert.deepEqual(pick([event, ...input, live, at(-1)]), [upcoming[0], upcoming[1], live]);
  assert.deepEqual(pick([event, live, upcoming[0]]), [upcoming[0], live, event]);
});

test('home falls back to the latest completed visits only when nothing is upcoming', () => {
  const recent = at(-4, 0);
  const older = at(-2, -1);
  const next = at(1);
  assert.deepEqual(pick([recent, next, older]), [next]);
  assert.deepEqual(pick([older, recent]), [recent, older]);
  assert.deepEqual(pick([older, recent, event]), [event, recent, older]);
  const live = at(-1, 1);
  const earliest = at(-2, 1);
  assert.deepEqual(pick([older, recent, live, event, earliest]), [earliest, live, recent]);
  assert.deepEqual(pick([event]), [event]);
  assert.deepEqual(pick([]), []);
});
