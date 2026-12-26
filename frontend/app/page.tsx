import Stage from '@/components/stage/Stage';
import JsonLd from '@/components/seo/JsonLd';
import { PUBLIC_SITE_URL } from '@/lib/seo';
import PublicationImage from '@/components/ui/PublicationImage';
import HomeSearch from '@/features/home/components/HomeSearch';
import NextPage from '@/components/stage/NextPage';
import ProgrammeCalendar from '@/features/events/components/ProgrammeCalendar';
import { programmeKey, programmePhotos } from '@/features/events/components/ProgrammeList';
import ScheduleNotice from '@/features/events/components/ScheduleNotice';
import { loadSchedule } from '@/features/events/lib/load-schedule';
import { eventHighlights, eventStatus, statusLabels } from '@/features/events/lib/event-status';
import { eventClock, eventDate } from '@/features/events/lib/event-time';
import { fetchCategories, type Site } from '@/lib/api';
import { thumbnailProps } from '@/lib/media';
import { siteKey, stagePhotos } from '@/features/sites/lib/stage-photos';
import { HOMEPAGE_PLACES } from '@/lib/domain-contracts';
import Portrait from '@/features/about/components/Portrait';
import { aboutKey, aboutOrder } from '@/features/about/lib/about-content';
import { TEAM_PAGE, portraitRow, teamMembers } from '@/features/about/lib/team';
import { organisation } from '@/lib/api/server-cache';
import styles from '@/features/home/components/Home.module.css';

export const dynamic = 'force-dynamic';

// The three parts of a guide that a featured place opens directly.
const WAYS = [['history', 'History'], ['architecture', 'Architecture'], ['culture', 'Culture']] as const;

// Home (/): search and the next programme, who we are and the types of place, four featured places, then the programmes.
export default async function Home() {
  const [{ sites: { items }, groups, notice, nextChange }, categories, { about }] = await Promise.all([loadSchedule(), fetchCategories().catch(() => []), organisation()]);
  const team = portraitRow(teamMembers(about));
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
  const [lead, ...others] = [...current.slice(0, 3), ...groups.past.slice(0, 1)];
  const coming = lead && lead !== groups.past[0] ? lead : undefined;
  const rest = coming ? others : lead ? [lead] : [];
  // The first About page shows a group with its guide, so its photograph stands beside the introduction.
  const [intro] = aboutOrder(about).filter(page => page.heroImage);
  const photos = {
    ...Object.assign({}, ...places.map(site => stagePhotos(site, WAYS.length + 1))),
    ...Object.assign({}, ...types.map(({ site }) => stagePhotos(site, 1))),
    ...(intro && { [aboutKey(intro.slug)]: { src: intro.heroImage!, alt: intro.title } }),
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
      <Stage full photos={photos} cover={
        <div className={styles.cover}>
          <h1 id="home-title">Explore heritage sites</h1>
          <div>
            <p>The history, architecture and culture of places around the world.</p>
            <HomeSearch />
            <a className={styles.down} href="#about" aria-label="Go to the introduction">↓</a>
          </div>
        </div>
      }>
        <section id="about" className={styles.about} aria-labelledby="about-title" data-step="" data-photo={intro && aboutKey(intro.slug)}>
          <div className="section-head">
            <h2 id="about-title">About HeritageTrail</h2>
            <a className="text-link" href="/about">About us</a>
          </div>
          <p className={'lead-line ' + styles.introduction}>
            HeritageTrail is a heritage organisation in Huế, Vietnam. It publishes free illustrated guides to sites around the world and organises walks, talks and exhibitions with local guides. Both are intended for travellers, students and general readers.
          </p>
          {team.length > 0 && (
            <a className={styles.team} href={'/about/' + TEAM_PAGE}>
              <span className={styles.faces}>{team.map(person => <Portrait key={person.title} name={person.title} picture={person.picture} />)}</span>
              <span className="text-link">Our team</span>
            </a>
          )}
        </section>
        {types.length > 0 && <>
          <div className="section-head"><h2>Types of place</h2></div>
          <div className="place-list">
            {types.map(({ id, name, site }) => (
              <a key={id} href={'/explore#kind-' + id} data-step="" data-photo={siteKey(site.slug)}><span className="name">{name}</span></a>
            ))}
          </div>
        </>}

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
      </Stage>

      <section id="programmes" aria-labelledby="programmes-title">
        {coming && (
          <NextPage href={'/events/' + coming.slug} name={coming.title} photoKey={programmeKey(coming.slug)} photo={programmePhotos([coming], items)[programmeKey(coming.slug)]}
            label={<><b>{eventStatus(coming) === 'ongoing' ? statusLabels.ongoing : 'Next programme'}</b> <time dateTime={coming.startDate}>{eventDate(coming.startDate, coming.timeZone)}, {eventClock(coming.startDate, coming.timeZone).time}</time>, {coming.venue}</>} />
        )}
        <div className={styles.programmes}>
          <div className="section-head">
            <h2 id="programmes-title">{coming ? 'More programmes' : 'Programmes'}</h2>
            <a className="text-link" href="/events">All programmes</a>
          </div>
          <ScheduleNotice notice={notice} nextChange={nextChange} />
          <ProgrammeCalendar events={rest} sites={items} mixed />
        </div>
      </section>
    </>
  );
}
