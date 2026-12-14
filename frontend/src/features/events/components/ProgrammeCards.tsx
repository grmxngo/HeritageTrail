// Programme cards in a three-column grid: photograph with the date on it, time and kind, title, venue, and
// "View programme". A card links to the programme page.

import Image from 'next/image';
import Link from 'next/link';
import { media } from '@/lib/api';
import type { EventItem, Site } from '@/lib/api';
import { eventClock } from '../lib/event-time';
import { programmeLabel } from '../lib/programme-types';
import { eventStatus } from '../lib/event-status';
import styles from './ProgrammeCards.module.css';

export default function ProgrammeCards({
  events,
  sites,
}: {
  events: EventItem[];
  sites: Site[];
}) {
  return (
    <div className={styles.grid}>
      {events.map((event) => {
        const site = sites.find((item) => item.id === event.siteId);
        // The programme's own poster, or the photograph of its site when it has none.
        const image = event.posterUrl || site?.images[0];
        // Day, month, year and time in the clock of the venue.
        const clock = eventClock(event.startDate, event.timeZone);
        return (
          <Link
            key={event.id}
            href={'/events/' + event.slug}
            className={styles.card}
          >
            <div className={styles.image}>
              {image && (
                <Image
                  src={media(image)}
                  alt={event.posterUrl ? event.title : site?.name || ''}
                  fill
                  sizes="(max-width: 700px) 100vw, 33vw"
                  unoptimized={/^https?:/.test(image)}
                />
              )}
              <span className={styles.date}>
                <strong>{clock.day}</strong>
                <span>
                  {clock.month} {clock.year}
                </span>
              </span>
              {site && !event.posterUrl && (
                <span className={styles.place}>{site.name}</span>
              )}
            </div>
            <div className={styles.meta}>
              <span>{clock.time} · local time</span>
              <span>{programmeLabel(event.type)}</span>
            </div>
            <h3>{event.title}</h3>
            <p>{event.venue}</p>
            <span className={styles.action}>
              {{ upcoming: 'View programme', ongoing: 'Happening now', past: 'Past programme' }[eventStatus(event)]}
            </span>
          </Link>
        );
      })}
    </div>
  );
}
