import styles from './page.module.css';
import { fetchAllSites, fetchEvents } from '@/lib/api';
import Image from 'next/image';
import { thumbnailProps } from '@/lib/media';
import PageHeader from '@/components/ui/PageHeader';
import Link from 'next/link';
import {
  PROGRAMME_TYPES,
  programmeLabel,
  isProgrammeType,
} from '@/features/events/lib/programme-types';
import { eventClock } from '@/features/events/lib/event-time';
import { programmeImage } from '@/features/events/lib/programme-image';
import { groupProgrammes, statusLabels } from '@/features/events/lib/event-status';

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
  const type = isProgrammeType(sp.type) ? sp.type : undefined;
  const [{ items }, sites] = await Promise.all([
    fetchEvents(true, type),
    fetchAllSites(),
  ]);
  const { ongoing, upcoming, past } = groupProgrammes(items);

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
        {PROGRAMME_TYPES.map(([code, , plural]) => (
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

      {!items.length && <p>No events in this selection.</p>}
      {[
        { title: statusLabels.ongoing, programmes: ongoing },
        { title: statusLabels.upcoming, programmes: upcoming },
        { title: `${statusLabels.past} events`, programmes: past },
      ].map(({ title, programmes }) => programmes.length ? (
        <section className={styles.schedule} key={title}>
          <h2>{title} <small className={styles.note}>Local time</small></h2>
          {programmes.map(event => {
            const clock = eventClock(event.startDate, event.timeZone);
            const image = programmeImage(event, sites.items);
            return <a key={event.id} className={styles.row} href={'/events/' + event.slug}>
              <time dateTime={event.startDate}>
                <strong>{clock.day}</strong> {clock.month} {clock.year}
              </time>
              <div className={styles.info}>
                <span className="eyebrow">{programmeLabel(event.type)}</span>
                <h3>{event.title}</h3>
                <span>{event.venue}</span>
              </div>
              <div className={styles.clock}>
                {clock.weekday} · {clock.time}
                <small>{clock.zone.replaceAll('_', ' ')} ({clock.offset})</small>
              </div>
              {image && <Image {...thumbnailProps(image)} alt="" width={240} height={160} sizes="(max-width: 560px) 72px, (max-width: 850px) 24vw, 16vw" />}
            </a>;
          })}
        </section>
      ) : null)}
    </div>
  );
}
