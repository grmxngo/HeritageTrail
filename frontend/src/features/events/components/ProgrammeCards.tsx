// Programme dates follow the venue’s clock.

import Image from 'next/image';
import Link from 'next/link';
import { imageProps } from '@/lib/media';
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
      {events.map((event, index) => {
        const site = sites.find((item) => item.id === event.siteId);
        // The programme's own poster, or the photograph of its site when it has none.
        const image = event.posterUrl || site?.images[0];
        // Day, month, year and time in the clock of the venue.
        const clock = eventClock(event.startDate, event.timeZone);
        return (
          <Link
            key={event.id}
            href={'/events/' + event.slug}
            prefetch={false}
            className={index === 0 ? `${styles.card} ${styles.lead}` : styles.card}
          >
            <div className={styles.image}>
              {image && (
                <Image
                  {...imageProps(image)}
                  alt=""
                  fill
                  sizes={index === 0 ? '(max-width: 1000px) 94vw, 50vw' : '(max-width: 550px) 50vw, (max-width: 1000px) 280px, 22vw'}
                />
              )}
            </div>
            <div className={styles.info}>
              <div className={styles.kind}>
                {programmeLabel(event.type)} · {{ upcoming: 'Upcoming', ongoing: 'Happening now', past: 'Past' }[eventStatus(event)]}
                <span aria-hidden="true">↗</span>
              </div>
              <time dateTime={event.startDate}>
                <strong>{clock.day} {clock.month} {clock.year}</strong>
                <span>{clock.time} · {clock.offset}</span>
              </time>
              <h3>{event.title}</h3>
              <p>{event.venue}</p>
            </div>
          </Link>
        );
      })}
    </div>
  );
}
