// Programme dates follow the venue’s clock.

import Image from 'next/image';
import Link from 'next/link';
import { imageProps } from '@/lib/media';
import type { EventItem, Site } from '@/lib/api';
import { eventClock } from '../lib/event-time';
import { programmeLabel } from '../lib/programme-types';
import { type ProgrammeHighlight, statusLabels } from '../lib/event-status';
import { programmeImage } from '../lib/programme-image';
import styles from './ProgrammeCards.module.css';

export default function ProgrammeCards({
  events,
  sites,
}: {
  events: ProgrammeHighlight<EventItem>[];
  sites: Site[];
}) {
  return (
    <div className={styles.grid}>
      {events.map(({ event, status }, index) => {
        const image = programmeImage(event, sites);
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
                  sizes={index === 0 ? '(max-width: 1000px) 94vw, 50vw' : '(max-width: 550px) 28vw, (max-width: 1000px) 160px, 14vw'}
                />
              )}
            </div>
            <div className={styles.info}>
              <div className={styles.kind}>
                {programmeLabel(event.type)} · {statusLabels[status]}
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
