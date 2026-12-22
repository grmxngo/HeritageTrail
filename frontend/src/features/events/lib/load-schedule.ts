import { fetchAllSites, fetchEvents } from '@/lib/api';
import { ApiError } from '@/lib/api/http';
import { groupEvents } from './event-status';

// Both pages need the directory for programme photos. Keep it usable when
// only the schedule request fails, and never present an error as an empty week.
export async function loadSchedule(type?: string) {
  const [sites, result] = await Promise.all([
    fetchAllSites(),
    fetchEvents(true, type).catch(error => {
      if (error instanceof ApiError) return null;
      throw error;
    }),
  ]);
  const items = result?.items;
  const valid = Array.isArray(items) ? items.filter(event =>
    event && Date.parse(event.startDate) < Date.parse(event.endDate)) : [];
  const groups = groupEvents(valid);
  const { upcoming, ongoing } = groups;

  let notice = '';
  if (!Array.isArray(items)) notice = 'The schedule is temporarily unavailable. Please try again shortly.';
  else if (valid.length !== items.length) notice = 'Some programme dates are unavailable.';
  else if (!items.length && type) notice = 'No events in this selection.';
  else if (!upcoming.length) notice = type
    ? 'No upcoming programmes in this selection.'
    : 'No upcoming programmes.';

  // A later start can still finish first. Check all live end times.
  let nextChange = upcoming.length ? Date.parse(upcoming[0].startDate) : null;
  for (const event of ongoing) {
    const end = Date.parse(event.endDate);
    if (nextChange === null || end < nextChange) nextChange = end;
  }
  return { sites, groups, notice, nextChange };
}
