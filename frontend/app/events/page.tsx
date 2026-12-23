import styles from './page.module.css';
import PublicationImage from '@/components/ui/PublicationImage';
import { thumbnailProps } from '@/lib/media';
import PageHeader from '@/components/ui/PageHeader';
import Link from 'next/link';
import {
  EVENT_TYPES,
  eventTypeLabel,
  isEventType,
} from '@/features/events/lib/event-types';
import { eventClock, programmeTime } from '@/features/events/lib/event-time';
import { eventImage } from '@/features/events/lib/event-image';
import { statusLabels } from '@/features/events/lib/event-status';
import { loadSchedule } from '@/features/events/lib/load-schedule';
import ScheduleNotice from '@/features/events/components/ScheduleNotice';

// Events page (/events): coming, current and past programmes. ?type= shows one kind only.
export const metadata = {
  title: 'Events',
  description: 'Upcoming and past heritage walks, exhibitions, talks and cultural activities worldwide.',
  alternates: { canonical: '/events' },
};

export const dynamic = 'force-dynamic';

export default async function EventsPage({
  searchParams,
}: {
  searchParams: Promise<{ type?: string }>;
}) {
  const sp = await searchParams;
  // An unknown type in the address is ignored and all programmes are shown.
  const type = isEventType(sp.type) ? sp.type : undefined;
  const { sites, groups, notice, nextChange } = await loadSchedule(type);

  return (
    <div>
      <PageHeader title="Events" />
      <nav aria-label="Filter by programme type" className="filter-row">
        <Link
          href="/events"
          className="chip"
          aria-current={!type ? 'true' : undefined}
        >
          All programmes
        </Link>
        {EVENT_TYPES.map(([code, , plural]) => (
          <Link
            key={code}
            href={`/events?type=${code}`}
            className="chip"
            aria-current={type === code ? 'true' : undefined}
          >
            {plural}
          </Link>
        ))}
      </nav>

      <ScheduleNotice notice={notice} nextChange={nextChange} />
      {/* One group for each status. Empty groups are left out. */}
      {[
        { title: statusLabels.upcoming, programmes: groups.upcoming },
        { title: statusLabels.ongoing, programmes: groups.ongoing },
        { title: `${statusLabels.past} events`, programmes: groups.past },
      ].map(({ title, programmes }) => programmes.length ? (
        <section className={styles.schedule} key={title}>
          <h2>{title} <small className={styles.note}>Local time</small></h2>
          {programmes.map(event => {
            // Dates are shown in the local time of the place, not of the visitor.
            const clock = eventClock(event.startDate, event.timeZone);
            const image = eventImage(event, sites.items);
            return <a key={event.id} className={styles.row} href={'/events/' + event.slug}>
              <time dateTime={event.startDate}>
                <strong>{clock.day}</strong> {clock.month} {clock.year}
              </time>
              <div className={styles.info}>
                <span className="eyebrow">{eventTypeLabel(event.type)}</span>
                <h3>{event.title}</h3>
                <span>{event.venue}</span>
                {event.progress && <div className={styles.note}>
                  {event.progress.registered}{event.progress.capacity != null && ' / ' + event.progress.capacity} registered
                  {event.progress.finished ? ' · Finished' : event.progress.currentStep > 0
                    ? ' · Stop ' + event.progress.currentStep + ' of ' + event.itinerary.length
                    : event.progress.capacity === event.progress.registered ? ' · Full' : ''}
                </div>}
              </div>
              <div className={styles.clock}>
                {event.meetingDate && <strong>Meet {programmeTime(event.meetingDate, event.startDate, event.timeZone)} · </strong>}
                {clock.weekday} · {clock.time}
                <small>{clock.zone.replaceAll('_', ' ')} ({clock.offset})</small>
              </div>
              {image && <PublicationImage {...thumbnailProps(image)} alt="" width={240} height={160} sizes="(max-width: 560px) 72px, (max-width: 850px) 24vw, 16vw" />}
            </a>;
          })}
        </section>
      ) : null)}
    </div>
  );
}
