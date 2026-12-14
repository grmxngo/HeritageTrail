// Unit test — PROGRAMME_TYPES / programmeLabel / isProgrammeType: the four programme kinds of the brief.
import test from 'node:test';
import assert from 'node:assert/strict';
import { loadTsModule } from './helpers/load-ts.mjs';

const { PROGRAMME_TYPES, programmeLabel, isProgrammeType } = await loadTsModule('../src/features/events/lib/programme-types.ts');

test('the specification names exactly four programme kinds', () => {
  assert.deepEqual(PROGRAMME_TYPES.map(([code]) => code), ['awareness', 'cultural', 'exhibition', 'walk']);
});

test('each stored code shows its readable name, never the raw code', () => {
  assert.equal(programmeLabel('walk'), 'Heritage walk');
  assert.equal(programmeLabel('cultural'), 'Cultural activity');
  assert.equal(programmeLabel('exhibition'), 'Exhibition');
  assert.equal(programmeLabel('awareness'), 'Heritage awareness');
});

test('the plural names are the ones the specification uses for the programme groups', () => {
  assert.deepEqual(PROGRAMME_TYPES.map(([, , plural]) => plural), ['Heritage awareness', 'Cultural activities', 'Exhibitions', 'Heritage walks']);
});

test('an unknown code stays visible instead of turning into an empty label', () => {
  assert.equal(programmeLabel('seminar'), 'seminar');
  assert.equal(isProgrammeType('seminar'), false);
  assert.equal(isProgrammeType(undefined), false);
  assert.equal(isProgrammeType('walk'), true);
});
