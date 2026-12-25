import Stage from '@/components/stage/Stage';
import JsonLd from '@/components/seo/JsonLd';
import { PUBLIC_SITE_URL, openingSentence } from '@/lib/seo';
import PublicationImage from '@/components/ui/PublicationImage';
import HomeSearch from '@/features/home/components/HomeSearch';
import ProgrammeList, { programmePhotos } from '@/features/events/components/ProgrammeList';
import ScheduleNotice from '@/features/events/components/ScheduleNotice';
import { loadSchedule } from '@/features/events/lib/load-schedule';
import { eventHighlights } from '@/features/events/lib/event-status';
import { eventDate } from '@/features/events/lib/event-time';
import { fetchCategories, type Site } from '@/lib/api';
import { thumbnailProps } from '@/lib/media';
import { siteKey, stagePhotos } from '@/features/sites/lib/stage-photos';
import { HOMEPAGE_PLACES } from '@/lib/domain-contracts';
import styles from '@/features/home/components/Home.module.css';

export const dynamic = 'force-dynamic';

// The three parts of a guide that a featured place opens directly.
const WAYS = [['history', 'History'], ['architecture', 'Architecture'], ['culture', 'Culture']] as const;

// Home (/): search and the next programme, four featured places, the types of place, then the next programmes.
export default async function Home() {
  const [{ sites: { items }, groups, notice, nextChange }, categories] = await Promise.all([loadSchedule(), fetchCategories().catch(() => [])]);
  const photographed = items.filter(site => site.images.length);
  // The places chosen by staff first, then others in order of name, so the page stays full.
  const rank = (site: Site) => site.homePlace ?? HOMEPAGE_PLACES + 1;
  const places = [...photographed].sort((a, b) => rank(a) - rank(b)).slice(0, HOMEPAGE_PLACES);
  const types = categories.flatMap(({ id, name }) => {
    const site = photographed.find(item => item.category === name && !item.isAssociated);
    return site ? [{ id, name, site }] : [];
  });
  // What is coming or happening now, and the last programme held.
  const current = eventHighlights(groups).filter(item => item.status !== 'past').map(item => item.event);
  const [next] = groups.upcoming;
  const programmes = [...current.slice(0, 3), ...groups.past.slice(0, 1)];
  const photos = {
    ...Object.assign({}, ...places.map(site => stagePhotos(site, WAYS.length + 1))),
    ...Object.assign({}, ...types.map(({ site }) => stagePhotos(site, 1))),
    ...programmePhotos(programmes, items),
  };

  return (
    <>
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
      <Stage photos={photos} cover={<>
        <h1 id="home-title">Explore heritage sites</h1>
        <p>The history, architecture and culture of places around the world.</p>
        <HomeSearch />
        {next && (
          <a className={styles.next} href={'/events/' + next.slug}>
            <span>Next programme</span> <b>{next.title}</b> <time dateTime={next.startDate}>{eventDate(next.startDate, next.timeZone)}</time>
          </a>
        )}
      </>}>
        <div className="section-head">
          <h2>Featured places</h2>
          <a className="text-link" href="/explore">All places</a>
        </div>
        {!places.length && <p>No sites available.</p>}
        {places.map(site => {
          const own = Object.entries(stagePhotos(site));
          return (
            <article key={site.id} className={styles.place} data-step="" data-photo={siteKey(site.slug)}>
              <small>{site.location}</small>
              <a href={'/sites/' + site.slug} data-photo={siteKey(site.slug)}><span className="name">{site.name}</span></a>
              <p>{openingSentence(site.historicalBackground, 60)}</p>
              <div className={styles.ways}>
                {WAYS.map(([id, name], at) => {
                  const [key, photo] = own[at + 1] ?? own[0];
                  return (
                    <a key={id} href={`/sites/${site.slug}#${id}`} data-photo={key}>
                      <span className="zoom"><PublicationImage {...thumbnailProps(photo.src)} alt="" fill sizes="(max-width: 800px) 30vw, 14vw" style={{ objectPosition: photo.focus }} /></span>
                      {name}
                    </a>
                  );
                })}
              </div>
            </article>
          );
        })}

        <section id="programmes" aria-labelledby="programmes-title">
          <div className="section-head">
            <h2 id="programmes-title">Programmes</h2>
            <a className="text-link" href="/events">All programmes</a>
          </div>
          <ScheduleNotice notice={notice} nextChange={nextChange} />
          <ProgrammeList events={programmes} />
        </section>

        {types.length > 0 && <>
          <div className="section-head"><h2>Types of place</h2></div>
          <div className="place-list">
            {types.map(({ id, name, site }) => (
              <a key={id} href={'/explore#kind-' + id} data-step="" data-photo={siteKey(site.slug)}><span className="name">{name}</span></a>
            ))}
          </div>
        </>}
      </Stage>
    </>
  );
}
