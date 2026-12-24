type Schedule = { startDate: string; endDate: string; finished?: boolean; cancelled?: boolean };

export const statusLabels = {
  upcoming: 'Upcoming',
  ongoing: 'Happening now',
  cancelled: 'Cancelled',
  past: 'Held',
} as const;

type Status = keyof typeof statusLabels;
type Groups<T> = Record<Status, T[]>;
export type EventHighlight<T> = { event: T; status: Status };

// Milliseconds until the start. Negative once it has started.
export function untilStart(startDate: string, now = Date.now()) {
  return Date.parse(startDate) - now;
}

// A programme is past only after its end, not after its start.
export function eventStatus(event: Schedule, now = Date.now()): Status {
  if (event.cancelled) return 'cancelled';
  if (event.finished || Date.parse(event.endDate) <= now) return 'past';
  return untilStart(event.startDate, now) > 0 ? 'upcoming' : 'ongoing';
}

/** Nobody can take part any more: it is over, or it was cancelled. */
export const isClosed = (status: Status) => status === 'past' || status === 'cancelled';

// Use a single instant for the entire list, even at a programme boundary.
export function groupEvents<T extends Schedule>(items: T[], now = Date.now()) {
  const groups: Groups<T> = { upcoming: [], ongoing: [], cancelled: [], past: [] };
  for (const item of items) groups[eventStatus(item, now)].push(item);

  const byStart = (a: T, b: T) => Date.parse(a.startDate) - Date.parse(b.startDate);
  groups.ongoing.sort(byStart);
  groups.upcoming.sort(byStart);
  groups.cancelled.sort(byStart);
  groups.past.sort((a, b) => Date.parse(b.endDate) - Date.parse(a.endDate));
  return groups;
}

// Home has one lead and two smaller cards. Reserve a place for a live activity
// during a busy week, or a recent visit when there are no future dates.
export function eventHighlights<T>(groups: Groups<T>): EventHighlight<T>[] {
  const [first, second]: [Status, Status] = groups.upcoming.length
    ? ['upcoming', 'ongoing']
    : ['ongoing', 'past'];
  const lead = groups[first].slice(0, groups[second].length ? 2 : 3);
  const rest = groups[second].slice(0, 3 - lead.length);
  return [
    ...lead.map(event => ({ event, status: first })),
    ...rest.map(event => ({ event, status: second })),
  ];
}
