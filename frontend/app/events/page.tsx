// Programmes & events page: /events. Upcoming programmes first, then the ones already conducted — the brief asks
// the site to "flash the details of all the activities or the events which are going to happen or conducted".
// A filter narrows the list to one of the four programme kinds (?type=walk, cultural, exhibition, awareness).

import styles from './page.module.css';
import { fetchEvents, fetchSites } from '@/lib/api';
import type { EventItem } from '@/lib/api/contracts';
import PageHeader from '@/components/ui/PageHeader';
import ProgrammeCards from '@/features/events/components/ProgrammeCards';
import Link from 'next/link';
import {
  PROGRAMME_TYPES,
  isProgrammeType,
} from '@/features/events/lib/programme-types';
import { eventDate } from '@/features/events/lib/event-time';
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
    fetchSites('pageSize=50'),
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
      {ongoing.length > 0 && (
        <section className={styles.upcoming} aria-labelledby="ongoing-heading">
          <div className="section-head"><h2 id="ongoing-heading">Happening now</h2></div>
          <ProgrammeCards events={ongoing} sites={sites.items} />
        </section>
      )}
      <section className={styles.upcoming}>
        <div className={`section-head ${styles.heading}`}>
          <h2>Upcoming</h2>

          <span className={styles.note}>
            Clock times are local to each venue
          </span>
        </div>
        {upcoming.length ? (
          <ProgrammeCards events={upcoming} sites={sites.items} />
        ) : (
          <p className="empty-state">
            New programmes will be announced here. You can explore our past
            events below.
          </p>
        )}
      </section>
      {past.length > 0 && (
        <section className={styles.past}>
          <div className="section-head">
            <h2>Past events</h2>
          </div>
          {past.map((ev) => (
            <Link
              key={ev.id}
              href={`/events/${ev.slug}`}
              className={styles.pastEvent}
            >
              <span>{ev.title}</span>

              <span className={styles.eventMeta}>
                {eventDate(ev.startDate, ev.timeZone)} · {ev.venue}
              </span>
            </Link>
          ))}
        </section>
      )}
    </div>
  );
}
