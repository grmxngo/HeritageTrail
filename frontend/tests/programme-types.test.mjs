// Unit test — PROGRAMME_TYPES / programmeLabel / isProgrammeType: the four programme kinds of the brief.
// The TypeScript source is transpiled in memory and imported as a data: module, so the real code is tested
// without a bundler or a running server. Run with: npm test

import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import ts from 'typescript';

// Exercise the real TypeScript module without a bundler, the same way http.test.mjs does.
const source = readFileSync(new URL('../src/features/events/lib/programme-types.ts', import.meta.url), 'utf8');
const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 } });
const { PROGRAMME_TYPES, programmeLabel, isProgrammeType } = await import('data:text/javascript;base64,' + Buffer.from(outputText).toString('base64'));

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
