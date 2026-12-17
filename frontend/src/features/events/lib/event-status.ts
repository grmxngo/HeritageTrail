type Schedule = { startDate: string; endDate: string };

export const statusLabels = {
  upcoming: 'Upcoming',
  ongoing: 'Happening now',
  past: 'Past',
} as const;

type Status = keyof typeof statusLabels;
export type ProgrammeHighlight<T> = { event: T; status: Status };

export function untilStart(startDate: string, now = Date.now()) {
  return Date.parse(startDate) - now;
}

export function eventStatus(event: Schedule, now = Date.now()): Status {
  if (Date.parse(event.endDate) <= now) return 'past';
  return untilStart(event.startDate, now) > 0 ? 'upcoming' : 'ongoing';
}

// Use a single instant for the entire list, even at a programme boundary.
export function groupProgrammes<T extends Schedule>(items: T[], now = Date.now()) {
  const groups: Record<Status, T[]> = { ongoing: [], upcoming: [], past: [] };
  for (const item of items) groups[eventStatus(item, now)].push(item);

  const byStart = (a: T, b: T) => Date.parse(a.startDate) - Date.parse(b.startDate);
  groups.ongoing.sort(byStart);
  groups.upcoming.sort(byStart);
  groups.past.sort((a, b) => Date.parse(b.endDate) - Date.parse(a.endDate));
  return groups;
}


// Keep one current visit and a record of the latest activity when both exist.
// Carry the status from the grouping pass so cards never sample a second clock.
export function programmeHighlights<T extends Schedule>(items: T[], now = Date.now()): ProgrammeHighlight<T>[] {
  const groups = groupProgrammes(items, now);
  const entries = (status: Status) => groups[status].map(event => ({ event, status }));
  const ongoing = entries('ongoing');
  const current = [...ongoing.slice(0, 1), ...entries('upcoming'), ...ongoing.slice(1)];
  return [...current.slice(0, groups.past.length ? 2 : 3), ...entries('past')].slice(0, 3);
}
