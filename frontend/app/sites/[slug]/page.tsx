import RelatedPhotographs from '@/features/gallery/components/RelatedPhotographs';
// Site detail page (/sites/{slug}). Server-rendered dynamically so admin updates appear immediately.
import styles from './page.module.css';
import type { Metadata } from 'next';
import SiteStory from '@/features/sites/components/SiteStory';
import { ApiError } from '@/lib/api/http';
import { fetchSiteEvents, fetchSites } from '@/lib/api';
import { media } from '@/lib/media';
import { getCachedSite } from '@/lib/api/server-cache';
import type { Site } from '@/lib/api/contracts';
import { notFound } from 'next/navigation';
import InviteForm from '@/features/sites/components/InviteForm';
import SiteCard from '@/features/sites/components/SiteCard';
import { eventDateTime } from '@/features/events/lib/event-time';
import { eventStatus, groupProgrammes } from '@/features/events/lib/event-status';
import { artDirection } from '@/features/sites/lib/direction';
import JsonLd from '@/components/seo/JsonLd';
import { locationMapUrl } from '@/lib/config';
import { PUBLIC_SITE_URL, summariseText } from '@/lib/seo';

// The browser tab and social shares show the site's name, summary and cover photograph.
export async function generateMetadata({ params }: { params: Promise<{ slug: string }> }): Promise<Metadata> {
  const { slug } = await params;
  // An unknown address still gets a title; the page itself then shows the 404 page.
  const site = await getCachedSite(slug).catch(() => undefined);
  if (!site) return { title: 'Heritage site' };

  const description = summariseText(site.historicalBackground || site.architectureSignificance);
  const { cover } = artDirection(site);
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

  // 1. Read the site (deduplicated with generateMetadata via React cache), its category neighbours and events.
  let site: Site;
  let siteEvents: Awaited<ReturnType<typeof fetchSiteEvents>>;
  let categorySites: Awaited<ReturnType<typeof fetchSites>>;
  try {
    site = await getCachedSite(slug);
    [siteEvents, categorySites] = await Promise.all([
      fetchSiteEvents(slug),
      fetchSites(`category=${encodeURIComponent(site.category)}&pageSize=50`),
    ]);
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) notFound();
    throw error;
  }

  // 2. Derive what the page shows.
  const { ongoing, upcoming, past } = groupProgrammes(siteEvents);
  const orderedEvents = [...ongoing, ...upcoming, ...past];
  // Continue around the category instead of always recommending its first three entries.
  const peers = categorySites.items.filter(item => item.category === site.category);
  const position = peers.findIndex(item => item.id === site.id);
  const related = [...peers.slice(position + 1), ...peers.slice(0, Math.max(0, position))].slice(0, 3);

  const direction = artDirection(site);
  const { cover } = direction;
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

      <SiteStory site={site} direction={direction} />

      <div className={styles.guide} style={{ '--accent': direction.art.ink } as React.CSSProperties}>
        {/* Location, facts, and the programmes that take place here. */}
        <section id="visit" className={styles.visit} aria-labelledby="visit-title">
          <div className={styles.chapter}>
            <div className={styles.chapterTitle}>
              <h2 id="visit-title">{site.location}</h2>
              {site.lat != null && site.lon != null && (
                <a className="btn" href={locationMapUrl(site.lat, site.lon)}>View on map</a>
              )}
              <RelatedPhotographs kind="site" id={site.id} />
            </div>
            <ul className={styles.facts}>
              {site.isAssociated && (
                <li>Associated site</li>
              )}
              {site.facts.map((fact) => (
                <li key={fact}>{fact}</li>
              ))}
              {site.guideName && <li>Guide: {site.guideName}</li>}
              {orderedEvents.map(event => (
                <li key={event.id}>
                  <a href={'/events/' + event.slug}>{event.title}</a>
                  {' · '}<time dateTime={event.startDate}>{eventDateTime(event.startDate, event.timeZone)}</time>
                  {eventStatus(event) === 'past' && ' · Past event'}
                </li>
              ))}
            </ul>
          </div>
        </section>

        <section id="share" className={styles.chapter} aria-labelledby="share-title">
          <div className={styles.chapterTitle}>
            <h2 id="share-title">Invite a friend</h2>
          </div>
          <InviteForm slug={site.slug} siteName={site.name} />
        </section>

        {/* More places of the same kind. */}
        {related.length > 0 && (
          <section className={styles.related} aria-labelledby="related-title">
            <h2 id="related-title">More {site.category.toLowerCase()}</h2>
            <div className="cards">
              {related.map((item) => (
                <SiteCard key={item.id} site={item} />
              ))}
            </div>
          </section>
        )}
      </div>
    </div>
  );
}
