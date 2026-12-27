// Programmes as lines: when, what and where. The guide of a place uses this list.
import type { EventItem, Site } from '@/lib/api';
import type { StagePhoto } from '@/components/stage/Stage';
import { eventImage } from '../lib/event-image';
import { eventStatus, isClosed, statusLabels } from '../lib/event-status';
import { eventClock, eventDate } from '../lib/event-time';

/** The key of a programme's photograph, the same on every page. */
export const programmeKey = (slug: string) => 'programme/' + slug;

/** The photographs of these programmes for a stage. One that is over loses its colour. */
export function programmePhotos(events: EventItem[], sites: Pick<Site, 'id' | 'coverImage' | 'images'>[]) {
  return Object.fromEntries(events.flatMap((event): [string, StagePhoto][] => {
    const src = eventImage(event, sites);
    return src ? [[programmeKey(event.slug), { src, alt: event.title + ', ' + event.venue, held: isClosed(eventStatus(event)) }]] : [];
  }));
}

/** "photographed" is off where the page has no stage photograph for these programmes. */
export default function ProgrammeList({ events, photographed = true }: { events: EventItem[]; photographed?: boolean }) {
  return (
    <div className="programme-list">
      {events.map(event => {
        const status = eventStatus(event);
        return (
          <a key={event.id} href={'/events/' + event.slug} className={isClosed(status) ? 'past' : undefined}
            {...(photographed ? { 'data-step': '', 'data-photo': programmeKey(event.slug) } : {})}>
            <span>
              <time dateTime={event.startDate}>
                {eventDate(event.startDate, event.timeZone)}{status === 'upcoming' && ', ' + eventClock(event.startDate, event.timeZone).time}
              </time>
              {status !== 'upcoming' && <em>, {(status === 'past' && event.finished ? 'Held' : statusLabels[status]).toLowerCase()}</em>}
            </span>
            <span className="name">{event.title}</span>
            <small>{event.venue}</small>
          </a>
        );
      })}
    </div>
  );
}
