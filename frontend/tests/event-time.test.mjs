// Unit test — eventClock / eventDate / eventDateTime: programme times are printed in the venue's zone.
// The TypeScript source is transpiled in memory and imported as a data: module, so the real code is tested
// without a bundler or a running server. Run with: npm test

import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import ts from 'typescript';

// Exercise the real TypeScript module without a bundler, the same way http.test.mjs does.
const source = readFileSync(new URL('../src/features/events/lib/event-time.ts', import.meta.url), 'utf8');
const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 } });
const { eventClock, eventDate, eventDateTime } = await import('data:text/javascript;base64,' + Buffer.from(outputText).toString('base64'));

// Put the machine's own clock far from every venue. The results below must not depend on it: a plain
// `new Date(iso).getDate()` would answer the 3rd for the Colosseum walk in this zone.
process.env.TZ = 'Asia/Ho_Chi_Minh';

test('an instant is read on the clock of its venue, not on the computer\'s', () => {
  const colosseum = eventClock('2026-12-02T18:30:00Z', 'Europe/Rome');
  assert.deepEqual(
    { day: colosseum.day, month: colosseum.month, year: colosseum.year, time: colosseum.time, offset: colosseum.offset },
    { day: '2', month: 'Dec', year: '2026', time: '19:30', offset: 'GMT+1' },
  );
});

test('the offset follows the date: the same zone is one hour further in summer', () => {
  assert.equal(eventClock('2026-07-02T17:30:00Z', 'Europe/Rome').time, '19:30');
  assert.equal(eventClock('2026-07-02T17:30:00Z', 'Europe/Rome').offset, 'GMT+2');
});

test('a zone east of the date line of the instant can move the day', () => {
  assert.equal(eventClock('2026-12-01T22:30:00Z', 'Asia/Amman').day, '2');
  assert.equal(eventClock('2026-12-01T22:30:00Z', 'Asia/Amman').time, '01:30');
});

test('zones offset by half hours keep their minutes', () => {
  const agra = eventClock('2026-12-14T09:30:00Z', 'Asia/Kolkata');
  assert.equal(agra.time, '15:00');
  assert.equal(agra.offset, 'GMT+5:30');
});

test('the formatted strings are the ones the pages print', () => {
  assert.equal(eventDate('2026-12-02T18:30:00Z', 'Europe/Rome'), '2 Dec 2026');
  assert.equal(eventDateTime('2026-12-02T18:30:00Z', 'Europe/Rome'), 'Wed, 2 Dec 2026, 19:30');
});

test('a record without a usable zone is read on the UTC clock instead of failing the page', () => {
  assert.equal(eventClock('2026-12-02T18:30:00Z').time, '18:30');
  assert.equal(eventClock('2026-12-02T18:30:00Z', 'Mars/Olympus_Mons').time, '18:30');
  assert.equal(eventDate('2026-12-02T18:30:00Z', undefined), '2 Dec 2026');
});
