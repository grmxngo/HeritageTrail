/** A programme enters the archive when it ends, not when it starts. */
export function eventStatus(event: { startDate: string; endDate: string }, now = Date.now()): 'upcoming' | 'ongoing' | 'past' {
  if (Date.parse(event.endDate) <= now) return 'past';
  return Date.parse(event.startDate) > now ? 'upcoming' : 'ongoing';
}
