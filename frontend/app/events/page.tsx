// Programmes & events page: /events. Upcoming programmes first, then the ones already conducted — the brief asks
// the site to "flash the details of all the activities or the events which are going to happen or conducted".
// A filter narrows the list to one of the four programme kinds (?type=walk, cultural, exhibition, awareness).

import styles from './page.module.css';
import { fetchAllSites, fetchEvents, mediaThumb } from '@/lib/api';
import type { EventItem } from '@/lib/api/contracts';
import PageHeader from '@/components/ui/PageHeader';
import Link from 'next/link';
import {
  PROGRAMME_TYPES,
  programmeLabel,
  isProgrammeType,
} from '@/features/events/lib/programme-types';
import { eventClock } from '@/features/events/lib/event-time';
import { eventStatus } from '@/features/events/lib/event-status';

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
  const now = Date.now();
  const byStart = (a: EventItem, b: EventItem) =>
    Date.parse(a.startDate) - Date.parse(b.startDate);
  // "Now" is read once so both lists are split at the same instant.
  const upcoming = items
    .filter((e) => eventStatus(e, now) === 'upcoming')
    .sort(byStart);
  // Conducted programmes, the most recent first.
  const past = items
    .filter((e) => eventStatus(e, now) === 'past')
    .sort(byStart)
    .reverse();

  const ongoing = items.filter(e => eventStatus(e, now) === 'ongoing').sort(byStart);

  return (
    <div>
      <PageHeader
        eyebrow="Experience these places"
        title="Programmes & events"
        lede="Walks, exhibitions and cultural encounters."
      />
      <nav aria-label="Filter by programme type" className={styles.filters}>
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
      <p className={styles.note}>Start times are local to each venue. You can register interest until the programme begins.</p>
      {[
        { title: 'Happening now', programmes: ongoing },
        { title: 'Upcoming', programmes: upcoming },
        { title: 'Past events', programmes: past },
      ].map(({ title, programmes }) => (programmes.length || programmes === upcoming) ? (
        <section className={styles.schedule} key={title}>
          <h2>{title}</h2>
          {!programmes.length && <p>No upcoming dates in this selection.</p>}
          {programmes.map(event => {
            const clock = eventClock(event.startDate, event.timeZone);
            const image = event.posterUrl || sites.items.find(site => site.id === event.siteId)?.images[0];
            return <Link key={event.id} className={styles.row} href={'/events/' + event.slug}>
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
              {image && <img alt="" src={mediaThumb(image)} loading="lazy" />}
            </Link>;
          })}
        </section>
      ) : null)}
    </div>
  );
}
