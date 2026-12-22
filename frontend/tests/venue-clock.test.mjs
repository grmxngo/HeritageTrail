// Visitors must see the clock of the venue, in winter and in summer time, for every IANA zone the console accepts.
// The expected offsets are the same reference table the backend tests use.
import test from 'node:test';
import assert from 'node:assert/strict';
import { eventClock, eventDateTime } from '../src/features/events/lib/event-time.ts';
import { timeZones } from './support/seed.mjs';

const pad = number => String(number).padStart(2, '0');
const label = minutes => {
  const size = Math.abs(minutes);
  return 'GMT' + (minutes < 0 ? '-' : '+') + Math.floor(size / 60) + (size % 60 ? ':' + pad(size % 60) : '');
};

for (const { zone, january, july } of timeZones) {
  for (const [season, month, minutes] of [['January', '01', january], ['July', '07', july]]) {
    test(`${zone} shows its own local time in ${season}`, () => {
      const instant = `2030-${month}-15T12:00:00Z`;
      const local = new Date(Date.parse(instant) + minutes * 60000);
      const clock = eventClock(instant, zone);
      assert.equal(clock.time, pad(local.getUTCHours()) + ':' + pad(local.getUTCMinutes()));
      assert.equal(clock.day, String(local.getUTCDate()));
      // UTC itself prints "GMT"; places that share its clock print "GMT+0".
      assert.equal(clock.offset === 'GMT' ? 'GMT+0' : clock.offset, label(minutes));
      assert.equal(clock.zone, zone);
      assert.ok(eventDateTime(instant, zone).endsWith(`${clock.day} ${clock.month} 2030, ${clock.time}`));
    });
  }
}
