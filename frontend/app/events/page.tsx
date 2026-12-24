import ProgrammeCalendar from '@/features/events/components/ProgrammeCalendar';
import ScheduleNotice from '@/features/events/components/ScheduleNotice';
import { statusLabels } from '@/features/events/lib/event-status';
import { EVENT_TYPES, isEventType } from '@/features/events/lib/event-types';
import { loadSchedule } from '@/features/events/lib/load-schedule';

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
  const sections = [
    { title: statusLabels.upcoming, programmes: groups.upcoming },
    { title: statusLabels.ongoing, programmes: groups.ongoing },
    // Its page stays for the people who registered. The list drops it once the day has gone by.
    { title: statusLabels.cancelled, programmes: groups.cancelled.filter(event => Date.parse(event.endDate) > Date.now()) },
    { title: 'Past', programmes: groups.past },
  ].filter(section => section.programmes.length);

  return (
    <>
      <header className="page-header"><h1>Events</h1></header>
      <nav aria-label="Filter by programme type" className="filter-row">
        <a href="/events" className="chip" aria-current={!type ? 'true' : undefined}>All</a>
        {EVENT_TYPES.map(([code, , plural]) => (
          <a key={code} href={`/events?type=${code}`} className="chip" aria-current={type === code ? 'true' : undefined}>{plural}</a>
        ))}
      </nav>
      <ScheduleNotice notice={notice} nextChange={nextChange} />
      {sections.map(section => (
        <section key={section.title} aria-label={section.title}>
          <div className="section-head"><h2>{section.title}</h2></div>
          <ProgrammeCalendar events={section.programmes} sites={sites.items} />
        </section>
      ))}
    </>
  );
}
