// Formats programme times in the clock of the venue. A programme stores UTC instants plus the IANA id of its zone;
// these helpers turn them into the text visitors read, whatever the viewer's own zone is.

// Format UTC instants in the venue’s IANA zone, independent of the viewer’s timezone.
interface EventClock {
  weekday: string;
  day: string;
  month: string;
  year: string;
  time: string;
  zone: string;
  offset: string;
}

const LOCALE = 'en-GB';

// Creating a formatter is expensive, so there is one per zone, made once and reused.
const formatters = new Map<string, Intl.DateTimeFormat>();

// One formatter for all parts of a date. The parts are picked out below.
function build(zone: string): Intl.DateTimeFormat {
  return new Intl.DateTimeFormat(LOCALE, {
    timeZone: zone,
    weekday: 'short',
    day: 'numeric',
    month: 'short',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
    // h23 keeps midnight as "00:xx"; without it some engines print "24:xx".
    hourCycle: 'h23',
    timeZoneName: 'shortOffset',
  });
}

// Returns the formatter of a zone; a zone the browser does not know falls back to UTC instead of failing.
function formatter(zone: string): Intl.DateTimeFormat {
  const known = formatters.get(zone);
  if (known) return known;
  let fmt: Intl.DateTimeFormat;
  let key = zone;
  try {
    fmt = build(zone);
  } catch {
    key = 'UTC';
    fmt = formatters.get(key) ?? build(key);
  }
  formatters.set(key, fmt);
  return fmt;
}

// Splits an instant into the date and time parts shown at the venue.
export function eventClock(iso: string, timeZone?: string): EventClock {
  const parts: Record<string, string> = {};
  for (const part of formatter(timeZone || 'UTC').formatToParts(new Date(iso))) parts[part.type] = part.value;
  return {
    weekday: parts.weekday,
    day: parts.day,
    month: parts.month,
    year: parts.year,
    time: `${parts.hour}:${parts.minute}`,
    zone: timeZone || 'UTC',
    offset: parts.timeZoneName,
  };
}

// Reads "5 Jan 2027".
export function eventDate(iso: string, timeZone?: string): string {
  const clock = eventClock(iso, timeZone);
  return `${clock.day} ${clock.month} ${clock.year}`;
}

// Reads "Tue, 5 Jan 2027, 19:30".
export function eventDateTime(iso: string, timeZone?: string): string {
  const clock = eventClock(iso, timeZone);
  return `${clock.weekday}, ${clock.day} ${clock.month} ${clock.year}, ${clock.time}`;
}

// A meeting or finish on another local day needs its own date.
export function programmeTime(iso: string, start: string, zone?: string): string {
  return eventDate(iso, zone) === eventDate(start, zone)
    ? eventClock(iso, zone).time : eventDateTime(iso, zone);
}
