import Image from 'next/image';
import Link from 'next/link';
import Icon, { categoryIcon } from '@/components/brand/Icon';
import { fetchSites, fetchEvents, media } from '@/lib/api';
import { getCachedAboutPages, getCachedCategories } from '@/lib/api/server-cache';
import JsonLd from '@/components/seo/JsonLd';
import { PUBLIC_SITE_URL } from '@/lib/seo';
import HomeHero from '@/features/home/components/HomeHero';
import PlaceStudy from '@/features/home/components/PlaceStudy';
import HeritageFilm from '@/features/home/components/HeritageFilm';
import Intro from '@/features/home/components/Intro';
import ProgrammeCards from '@/features/events/components/ProgrammeCards';
import { eventDate } from '@/features/events/lib/event-time';
import { eventStatus } from '@/features/events/lib/event-status';
import styles from './page.module.css';
import art from '@/features/home/home-art.json';
import { FIELD_LIMITS } from '@/lib/field-limits';

export const dynamic = 'force-dynamic';

export default async function Home() {
  const [sitesRes, eventsRes, categories, aboutPages] = await Promise.all([
    fetchSites('pageSize=50'), fetchEvents(true), getCachedCategories(), getCachedAboutPages(),
  ]);
  const featured = sitesRes.items.find(site => site.slug === art.siteSlug && site.images.length > 0);
  const selected = art.places.flatMap(({ slug }) => sitesRes.items.filter(site => site.slug === slug && site.images.length));
  const places = selected.length ? selected : sitesRes.items.filter(site => site.images.length).slice(0, 4);
  const now = Date.now();
  // An event remains current until it ends; an ongoing programme is not an archive item.
  const current = eventsRes.items.filter(event => eventStatus(event, now) !== 'past')
    .sort((a, b) => Date.parse(a.startDate) - Date.parse(b.startDate)).slice(0, 3);
  const past = eventsRes.items.filter(event => eventStatus(event, now) === 'past')
    .sort((a, b) => Date.parse(b.endDate) - Date.parse(a.endDate)).slice(0, 2);
  const organisation = aboutPages.find(page => page.slug === 'what-we-do');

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
      <Intro />
      <HomeHero site={featured || places[0]} />
      <section id="discover" className={styles.discover} aria-labelledby="discover-title">
        <div className={styles.heading} data-reveal>
          <div><p className="eyebrow">The heritage collection</p><h2 id="discover-title">Places and<br /><em>their histories.</em></h2></div>
          <Link className="text-link" href="/sites">All {sitesRes.total} heritage sites</Link>
        </div>
        <div className={styles.discoveryTools}>
          <nav className={styles.categories} aria-label="Explore heritage categories">
            {categories.map(category => (
              <Link key={category.id} href={'/sites?category=' + encodeURIComponent(category.name)}>
                <Icon name={categoryIcon(category.name)} />{category.name}
              </Link>
            ))}
          </nav>
          <form action="/sites" method="GET" role="search" className={styles.search}>
            <label className="sr-only" htmlFor="home-search">Search heritage sites</label>
            <input id="home-search" type="search" name="q" maxLength={FIELD_LIMITS.sites.q} placeholder="Place or country" />
            <button type="submit" aria-label="Search heritage sites"><Icon name="search" /></button>
          </form>
        </div>
        <div className={styles.places}>
          {places.map(site => {
            const selectedImage = art.places.find(place => place.slug === site.slug)?.image;
            // A curated crop is used only while the photo remains in the site's published collection.
            const image = selectedImage && site.images.includes(selectedImage) ? selectedImage : site.images[0];
            return (
              <Link key={site.id} href={'/sites/' + site.slug} className={styles.place} data-reveal>
                <div className={styles.placeImage}>
                  <Image src={media(image)} alt={site.name} fill sizes="(max-width: 700px) 100vw, 45vw" unoptimized={/^https?:/.test(image)} />
                </div>
                <div className={styles.placeCaption}>
                  <span>{site.category}</span><h3>{site.name}</h3><span>{site.location}</span>
                </div>
              </Link>
            );
          })}
        </div>
        <Link href="/explore" className="text-link">Explore places connected with HeritageTrail</Link>
      </section>

      <section id="programmes" className={styles.programmes} aria-labelledby="events-heading">
        <div className={styles.heading} data-reveal>
          <div><p className="eyebrow">Walks, exhibitions &amp; cultural encounters</p><h2 id="events-heading">Discover more,<br /><em>together.</em></h2></div>
          <Link className="text-link" href="/events">All programmes</Link>
        </div>
        <h3 className={styles.groupTitle}>In the calendar</h3>
        {current.length ? <ProgrammeCards events={current} sites={sitesRes.items} /> : <p>New programmes will be announced here.</p>}
        <div className={styles.archive}>
          <h3>Past programmes</h3>
          {past.length ? past.map(event => (
            <Link key={event.id} href={'/events/' + event.slug}>
              <span>{event.title}</span><time dateTime={event.startDate}>{eventDate(event.startDate, event.timeZone)}</time>
            </Link>
          )) : <p>Completed programmes will appear here.</p>}
        </div>
      </section>

      {featured && art.views.every(view => featured.images.includes(view.image)) && (
        <div className={styles.focus}>
          <PlaceStudy />
          <details className={styles.film}>
            <summary>Watch the Alhambra fountain</summary>
            <HeritageFilm />
          </details>
        </div>
      )}

      <section className={styles.organisation} aria-labelledby="mission-heading">
        {organisation?.heroImage && (
          <div className={styles.organisationImage} data-reveal>
            <Image src={media(organisation.heroImage)} alt="Visitors exploring a heritage site during a HeritageTrail programme" fill sizes="(max-width: 700px) 100vw, 45vw" unoptimized={/^https?:/.test(organisation.heroImage)} />
          </div>
        )}
        <div className={styles.organisationCopy} data-reveal>
          <p className="eyebrow">About HeritageTrail</p>
          <h2 id="mission-heading">A shared curiosity.<br /><em>A closer connection.</em></h2>
          <p>Heritage walks, cultural activities and exhibitions offer ways to learn about these places together.</p>
          <div className={styles.organisationLinks}>
            <Link className="btn" href="/about/what-we-do">Our work</Link>
            <Link className="text-link" href="/about/team">Meet the team</Link>
            <Link className="text-link" href="/contact">Get in touch</Link>
          </div>
        </div>
      </section>
    </div>
  );
}
