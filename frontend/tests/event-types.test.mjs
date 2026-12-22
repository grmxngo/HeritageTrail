// Unit test — EVENT_TYPES / eventTypeLabel / isEventType: the four programme kinds of the brief.
import test from 'node:test';
import assert from 'node:assert/strict';

import { EVENT_TYPES, eventTypeLabel, isEventType } from '../src/features/events/lib/event-types.ts';

test('the specification names exactly four programme kinds', () => {
  assert.deepEqual(EVENT_TYPES.map(([code]) => code), ['awareness', 'cultural', 'exhibition', 'walk']);
});

test('each stored code shows its readable name, never the raw code', () => {
  assert.equal(eventTypeLabel('walk'), 'Heritage walk');
  assert.equal(eventTypeLabel('cultural'), 'Cultural activity');
  assert.equal(eventTypeLabel('exhibition'), 'Exhibition');
  assert.equal(eventTypeLabel('awareness'), 'Heritage awareness');
});

test('the plural names are the ones the specification uses for the programme groups', () => {
  assert.deepEqual(EVENT_TYPES.map(([, , plural]) => plural), ['Heritage awareness', 'Cultural activities', 'Exhibitions', 'Heritage walks']);
});

test('an unknown code stays visible instead of turning into an empty label', () => {
  assert.equal(eventTypeLabel('seminar'), 'seminar');
  assert.equal(isEventType('seminar'), false);
  assert.equal(isEventType(undefined), false);
  assert.equal(isEventType('walk'), true);
});
