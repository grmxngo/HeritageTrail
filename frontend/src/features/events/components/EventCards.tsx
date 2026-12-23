// Programme dates follow the venue’s clock.

import PublicationImage from '@/components/ui/PublicationImage';
import Link from 'next/link';
import { imageProps } from '@/lib/media';
import type { EventItem, Site } from '@/lib/api';
import { eventClock, programmeTime } from '../lib/event-time';
import { eventTypeLabel } from '../lib/event-types';
import { type EventHighlight, statusLabels } from '../lib/event-status';
import { eventImage } from '../lib/event-image';
import styles from './EventCards.module.css';

export default function EventCards({
  events,
  sites,
}: {
  events: EventHighlight<EventItem>[];
  sites: Site[];
}) {
  const featured = events.findIndex(({ event, status }) => event.type === 'walk' && status !== 'past');
  return (
    <div className={styles.grid}>
      {events.map(({ event, status }, index) => {
        const image = eventImage(event, sites);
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
                <PublicationImage
                  {...imageProps(image)}
                  alt=""
                  fill
                  sizes={index === 0 ? '(max-width: 1000px) 180vw, 80vw' : '(max-width: 550px) 68vw, (max-width: 1000px) 380px, 32vw'}
                />
              )}
            </div>
            <div className={styles.info}>
              <div key={status} className={`${styles.kind} editorial-entry`}>
                {index === featured ? 'Featured walk' : eventTypeLabel(event.type)} · {statusLabels[status]}
              </div>
              <time dateTime={event.startDate}>
                <strong>{clock.day} {clock.month} {clock.year}</strong>
                <span>{event.meetingDate && <><strong>Meet {programmeTime(event.meetingDate, event.startDate, event.timeZone)}</strong> · Start </>}{clock.time} · {clock.offset}</span>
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
