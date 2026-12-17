import { Fragment, type CSSProperties } from 'react';
import Image from 'next/image';
import Link from 'next/link';
import HomeSites from './HomeSites';
import { fetchAllSites, fetchEvents } from '@/lib/api';
import { imageProps } from '@/lib/media';
import JsonLd from '@/components/seo/JsonLd';
import { PUBLIC_SITE_URL } from '@/lib/seo';
import HomeHero from '@/features/home/components/HomeHero';
import PlaceRail from '@/features/home/components/PlaceRail';
import ProgrammeCards from '@/features/events/components/ProgrammeCards';
import { groupProgrammes } from '@/features/events/lib/event-status';
import styles from './page.module.css';
import art from '@/features/home/home-art.json';

export const dynamic = 'force-dynamic';

export default async function Home() {
  const [sitesRes, eventsRes] = await Promise.all([
    fetchAllSites(), fetchEvents(true),
  ]);
  const featured = sitesRes.items.find(site => site.slug === art.siteSlug && site.images.length > 0);
  const selected = art.places.flatMap(({ slug }) => sitesRes.items.filter(site => site.slug === slug && site.images.length));
  const photographed = sitesRes.items.filter(site => site.images.length);
  const lead = featured || selected[0] || photographed[0];
  const places = [...selected, ...photographed.filter(site => !selected.includes(site))]
    .filter(site => site.id !== lead?.id).slice(0, 4);
  const collection = art.collection.flatMap(slug => {
    const site = photographed.find(item => item.slug === slug);
    if (!site || site === lead || places.includes(site)) return [];
    return [{ slug, name: site.name, location: site.location, image: site.images[0] }];
  });
  const programmes = groupProgrammes(eventsRes.items);
  // Reserve room for both the next visit and a record of our latest activity.
  const current = [...programmes.ongoing.slice(0, 1), ...programmes.upcoming, ...programmes.ongoing.slice(1)]
    .slice(0, programmes.past.length ? 2 : 3);
  const highlights = [...current, ...programmes.past.slice(0, 3 - current.length)];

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
      <HomeHero site={lead} />
      <HomeSites sites={sitesRes.items.map(({ slug, name, location, images }) => ({
        slug, name, location, image: images[0],
      }))}>
        <div className={styles.places} data-sequence={places.length > 1} style={{ '--count': places.length } as CSSProperties}>
          {places.map((site, i) => {
            const feature = art.places.find(place => place.slug === site.slug);
            const image = feature && site.images.includes(feature.image) ? feature.image : site.images[0];
            const href = '/sites/' + site.slug;
            const chapter = { '--chapter': '--place-' + i } as CSSProperties;
            return (
              <Fragment key={site.id}>
                <a href={href} className={styles.placeImage} style={chapter} aria-hidden="true" tabIndex={-1}>
                  <Image {...imageProps(image)} alt="" fill sizes="(max-width: 800px) 92vw, 51vw" />
                </a>
                <Link href={href} className={styles.placeCaption} style={chapter} prefetch={false}>
                  <span className="eyebrow">{site.category} · {site.location}</span>
                  <h3>{site.name} <span aria-hidden="true">↗</span></h3>
                  {feature && <p>{feature.line}</p>}
                </Link>
              </Fragment>
            );
          })}
        </div>
      </HomeSites>

      {highlights.length > 0 && (
        <section id="programmes" className={styles.programmes} aria-labelledby="events-heading">
          <div className={`${styles.heading} chapter-entry`}>
            <h2 id="events-heading">Our <em>programmes</em></h2>
            <Link className="text-link" prefetch={false} href="/events">All programmes <span aria-hidden="true">↗</span></Link>
          </div>
          <ProgrammeCards events={highlights} sites={sitesRes.items} />
        </section>
      )}
      {collection.length > 0 && <PlaceRail places={collection} />}
    </div>
  );
}
