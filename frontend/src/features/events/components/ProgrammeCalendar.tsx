// Programmes on the Events page and the homepage: the day first, then what and where, and a small photograph that opens into the page.
import PublicationImage from '@/components/ui/PublicationImage';
import type { EventItem, Site } from '@/lib/api';
import { mediaThumb } from '@/lib/media';
import { eventImage } from '../lib/event-image';
import { eventStatus, isClosed, statusLabels } from '../lib/event-status';
import { eventClock } from '../lib/event-time';
import { programmeKey } from './ProgrammeList';
import styles from './ProgrammeCalendar.module.css';

export default function ProgrammeCalendar({ events, sites, mixed = false }: {
  /** Programmes of every kind stand together, so a row says which one is on now or over. */
  mixed?: boolean;
  events: EventItem[]; sites: Pick<Site, 'id' | 'coverImage' | 'images'>[];
}) {
  return events.map(event => {
    const { day, month, year, weekday, time } = eventClock(event.startDate, event.timeZone);
    const status = eventStatus(event);
    const photo = eventImage(event, sites);
    return (
      <a key={event.id} href={'/events/' + event.slug} className={styles.row} data-past={isClosed(status) ? '' : undefined}
        data-photo={programmeKey(event.slug)}>
        <time dateTime={event.startDate}><b>{day}</b> {month} {year}</time>
        <span className="name">{event.title}</span>
        <small>{status === 'upcoming' && `${weekday} ${time}, `}{mixed && status !== 'upcoming' && (status === 'past' && event.finished ? 'Held' : statusLabels[status]) + ', '}{event.venue}{event.cancelReason && `. ${event.cancelReason}`}</small>
        {photo && (
          <span className={'carry zoom' + (isClosed(status) ? ' held' : '')}>
            <PublicationImage src={mediaThumb(photo)} unoptimized alt="" fill />
          </span>
        )}
      </a>
    );
  });
}
