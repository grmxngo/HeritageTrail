import Link from 'next/link';
import HomeSites from '@/features/home/components/HomeSites';
import SiteCard from '@/features/sites/components/SiteCard';
import JsonLd from '@/components/seo/JsonLd';
import { PUBLIC_SITE_URL, openingSentence } from '@/lib/seo';
import HomeHero from '@/features/home/components/HomeHero';
import EventCards from '@/features/events/components/EventCards';
import ScheduleNotice from '@/features/events/components/ScheduleNotice';
import { loadSchedule } from '@/features/events/lib/load-schedule';
import { eventHighlights } from '@/features/events/lib/event-status';
import styles from '@/features/home/components/Home.module.css';
import art from '@/features/home/home-art.json';

export const dynamic = 'force-dynamic';

export default async function Home() {
  const { sites: sitesRes, groups, notice, nextChange } = await loadSchedule();
  // Keep the cover and three featured links distinct, even after staff remove a place.
  const photographed = sitesRes.items.filter(site => site.images.length);
  const lead = photographed.find(site => site.slug === art.siteSlug) ?? photographed[0];
  const others = photographed.filter(site => site !== lead);
  const highlights = eventHighlights(groups);
  // Do not show a place twice: one already pictured under programmes goes to the back of the queue.
  const shown = new Set(highlights.map(({ event }) => event.siteId));
  const rank = (site: (typeof others)[number]) =>
    (shown.has(site.id) ? 0 : 2) + Number(art.featured.includes(site.slug));
  const places = others.sort((a, b) => rank(b) - rank(a)).slice(0, 3);

  return (
    <div className={styles.home}>
      <JsonLd
        data={{
          '@context': 'https://schema.org',
          '@graph': [
            {
              '@type': 'Organization',
              name: 'HeritageTrail',
              url: PUBLIC_SITE_URL,
              logo: `${PUBLIC_SITE_URL}/brand/identity/favicon.svg`,
            },
            {
              '@type': 'WebSite',
              name: 'HeritageTrail',
              url: PUBLIC_SITE_URL,
              potentialAction: {
                '@type': 'SearchAction',
                target: `${PUBLIC_SITE_URL}/sites?q={search_term_string}`,
                'query-input': 'required name=search_term_string',
              },
            },
          ],
        }}
      />
      <HomeHero site={lead} siteCount={sitesRes.items.length} />
      <section id="programmes" className={styles.programmes} aria-labelledby="events-heading">
        <div className={styles.heading}>
          <h2 id="events-heading">Our programmes</h2>
          <Link className="text-link" prefetch={false} href="/events">All programmes</Link>
        </div>
        <ScheduleNotice notice={notice} nextChange={nextChange} />
        {highlights.length > 0 && <EventCards events={highlights} sites={sitesRes.items} />}
      </section>

      <HomeSites siteCount={sitesRes.items.length}>
        <div className="cards">
          {places.map(site => <SiteCard key={site.id} site={site} text={openingSentence(site.historicalBackground)} />)}
        </div>
      </HomeSites>
    </div>
  );
}
