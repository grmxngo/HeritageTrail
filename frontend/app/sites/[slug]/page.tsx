import RelatedPhotographs from '@/features/gallery/components/RelatedPhotographs';
// Site detail page (/sites/{slug}). Server-rendered dynamically so admin updates appear immediately.
import styles from './page.module.css';
import type { Metadata } from 'next';
import SiteStory from '@/features/sites/components/SiteStory';
import { ApiError } from '@/lib/api/http';
import { media } from '@/lib/media';
import { getCachedGuide } from '@/lib/api/server-cache';
import { notFound } from 'next/navigation';
import InviteForm from '@/features/sites/components/InviteForm';
import SiteCard from '@/features/sites/components/SiteCard';
import { eventDateTime } from '@/features/events/lib/event-time';
import { eventStatus, groupEvents } from '@/features/events/lib/event-status';
import { coverImage } from '@/features/sites/lib/cover-image';
import JsonLd from '@/components/seo/JsonLd';
import { locationMapUrl } from '@/lib/config';
import { PUBLIC_SITE_URL, summariseText } from '@/lib/seo';

// The browser tab and social shares show the site's name, summary and cover photograph.
export async function generateMetadata({ params }: { params: Promise<{ slug: string }> }): Promise<Metadata> {
  const { slug } = await params;
  // An unknown address still gets a title; the page itself then shows the 404 page.
  const site = await getCachedGuide(slug).then(guide => guide.site).catch(() => undefined);
  if (!site) return { title: 'Heritage site' };

  const description = summariseText(site.historicalBackground || site.architectureSignificance);
  const cover = coverImage(site);
  const canonical = `/sites/${site.slug}`;
  return {
    title: site.name,
    description,
    alternates: { canonical },
    openGraph: {
      title: `${site.name} | HeritageTrail`,
      description,
      type: 'article',
      url: canonical,
      ...(cover ? { images: [{ url: media(cover), alt: `${site.name} in ${site.location}` }] } : {}),
    },
  };
}

// Always render on the server; nothing of this page is cached, because the admin can change a site at any time.
export const dynamic = 'force-dynamic';

export default async function SiteDetail({ params }: { params: Promise<{ slug: string }> }) {
  const { slug } = await params;

  // Share one request with metadata. Gallery links remain optional.
  let guide;
  try {
    guide = await getCachedGuide(slug);
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) notFound();
    throw error;
  }

  const { site, events, related } = guide;
  const { ongoing, upcoming, past } = groupEvents(events);
  const orderedEvents = [...ongoing, ...upcoming, ...past];

  const cover = coverImage(site);
  const siteUrl = `${PUBLIC_SITE_URL}/sites/${site.slug}`;

  return (
    <div className={styles.page}>
      <JsonLd
        data={{
          '@context': 'https://schema.org',
          '@graph': [
            {
              '@type': 'LandmarksOrHistoricalBuildings',
              name: site.name,
              description: summariseText(site.historicalBackground || site.architectureSignificance, 240),
              url: siteUrl,
              ...(cover ? { image: media(cover) } : {}),
              address: site.location,
              ...(site.lat != null && site.lon != null
                ? { geo: { '@type': 'GeoCoordinates', latitude: site.lat, longitude: site.lon } }
                : {}),
            },
            {
              '@type': 'BreadcrumbList',
              itemListElement: [
                { '@type': 'ListItem', position: 1, name: 'Home', item: `${PUBLIC_SITE_URL}/` },
                { '@type': 'ListItem', position: 2, name: 'Heritage sites', item: `${PUBLIC_SITE_URL}/sites` },
                { '@type': 'ListItem', position: 3, name: site.name, item: siteUrl },
              ],
            },
          ],
        }}
      />

      <SiteStory site={site}>
        <nav className={styles.shortcuts} aria-label="Plan your visit">
          {upcoming[0] && <a href={'/events/' + upcoming[0].slug}>
            {upcoming[0].title} · {upcoming[0].meetingDate ? 'Meet' : 'Start'} {eventDateTime(upcoming[0].meetingDate ?? upcoming[0].startDate, upcoming[0].timeZone)}
          </a>}
          <a href="#visit">{site.lat != null && site.lon != null ? 'Map and visit' : 'Visit details'}</a>
          <a href="#share">Invite a friend</a>
        </nav>
      </SiteStory>

      <div className={styles.guide}>
        {/* Practical advice, the map, and the programmes that take place here. History stays in the story above. */}
        <section id="visit" className={styles.visit} aria-labelledby="visit-title">
          <div className={styles.chapter}>
            <div className={styles.chapterTitle}>
              <h2 id="visit-title">Before you visit</h2>
              <p>{site.location}</p>
              {site.lat != null && site.lon != null && (
                <a className="btn" href={locationMapUrl(site.lat, site.lon)}>View on map</a>
              )}
              <RelatedPhotographs kind="site" id={site.id} />
            </div>
            <ul className={styles.facts}>
              {site.facts.map((fact) => (
                <li key={fact}>{fact}</li>
              ))}
              {site.guideName && <li>Guide: {site.guideName}</li>}
            </ul>
            {orderedEvents.length > 0 && <div className={styles.programmes}>
              <h3>Programmes here</h3>
              <ul className={styles.facts}>
              {orderedEvents.map(event => (
                <li key={event.id}>
                  <a href={'/events/' + event.slug}>{event.title}</a>
                  {event.meetingDate && <> · Meet {eventDateTime(event.meetingDate, event.timeZone)} · Starts</>}
                  {' · '}<time dateTime={event.startDate}>{eventDateTime(event.startDate, event.timeZone)}</time>
                  {eventStatus(event) === 'past' && ' · Past event'}
                </li>
              ))}
              </ul>
            </div>}
          </div>
        </section>

        <section id="share" className={styles.chapter} aria-labelledby="share-title">
          <div className={styles.chapterTitle}>
            <h2 id="share-title">Invite a friend</h2>
            <p>Send a friend a link to this guide by email.</p>
          </div>
          <InviteForm key={site.id} slug={site.slug} siteName={site.name} />
        </section>

        {/* More places of the same kind. */}
        {related.length > 0 && (
          <section className={styles.related} aria-labelledby="related-title">
            <h2 id="related-title">More {site.category.toLowerCase()}</h2>
            <div className="cards">
              {related.map((item) => (
                <SiteCard key={item.id} site={item} showCategory={false} />
              ))}
            </div>
          </section>
        )}
      </div>
    </div>
  );
}
