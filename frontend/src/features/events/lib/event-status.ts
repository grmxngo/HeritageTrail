type Schedule = { startDate: string; endDate: string };

export function eventStatus(event: Schedule, now = Date.now()): 'upcoming' | 'ongoing' | 'past' {
  if (Date.parse(event.endDate) <= now) return 'past';
  return Date.parse(event.startDate) > now ? 'upcoming' : 'ongoing';
}

// Use a single instant for the entire list, even at a programme boundary.
export function groupProgrammes<T extends Schedule>(items: T[], now = Date.now()) {
  const groups: Record<ReturnType<typeof eventStatus>, T[]> = { ongoing: [], upcoming: [], past: [] };
  for (const item of items) groups[eventStatus(item, now)].push(item);

  const byStart = (a: T, b: T) => Date.parse(a.startDate) - Date.parse(b.startDate);
  groups.ongoing.sort(byStart);
  groups.upcoming.sort(byStart);
  groups.past.sort((a, b) => Date.parse(b.endDate) - Date.parse(a.endDate));
  return groups;
}
