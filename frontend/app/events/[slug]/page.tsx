import RelatedPhotographs from '@/features/gallery/components/RelatedPhotographs';
// Programme detail page: /events/{slug}. Shows what the programme is, its itinerary step by step, the site it
// takes place at, the facts a visitor needs (start, end, venue, guide), and the button to register interest.
import styles from './page.module.css';
import type { Metadata } from 'next';
import Image from 'next/image';
import type { EventItem, Site } from '@/lib/api/contracts';
import { ApiError } from '@/lib/api/http';
import { fetchAllSites, media } from '@/lib/api';
import { getCachedEvent } from '@/lib/api/server-cache';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import InterestButton from '@/features/events/components/InterestButton';
import JsonLd from '@/components/seo/JsonLd';
import { PUBLIC_SITE_URL, summariseText } from '@/lib/seo';
import { programmeLabel } from '@/features/events/lib/programme-types';
import { eventClock, eventDateTime } from '@/features/events/lib/event-time';

// The browser tab and social shares show the programme's title, description and poster.
export async function generateMetadata({ params }: { params: Promise<{ slug: string }> }): Promise<Metadata> {
  const { slug } = await params;
  const programme: EventItem | null = await getCachedEvent(slug).catch(() => null);
  if (!programme) return { title: 'Programme' };

  const description = summariseText(programme.description);
  const canonical = `/events/${programme.slug}`;
  return {
    title: programme.title,
    description,
    alternates: { canonical },
    openGraph: {
      title: `${programme.title} | HeritageTrail`,
      description,
      type: 'article',
      url: canonical,
      ...(programme.posterUrl ? { images: [{ url: media(programme.posterUrl), alt: programme.title }] } : {}),
    },
  };
}

export const dynamic = 'force-dynamic';

export default async function EventDetail({ params }: { params: Promise<{ slug: string }> }) {
  const { slug } = await params;

  // 1. Read the programme (deduplicated via React cache), and — when tied to a site — find that site.
  let programme: EventItem;
  let site: Site | null = null;
  try {
    programme = await getCachedEvent(slug);
    if (programme.siteId) {
      const all = await fetchAllSites();
      site = all.items.find((item: Site) => item.id === programme.siteId) || null;
    }
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) notFound();
    throw error;
  }

  // 2. Times are printed in the clock of the venue, whatever the visitor's own zone is.
  const starts = eventDateTime(programme.startDate, programme.timeZone);
  const ends = eventDateTime(programme.endDate, programme.timeZone);
  const clock = eventClock(programme.startDate, programme.timeZone);
  const eventUrl = `${PUBLIC_SITE_URL}/events/${programme.slug}`;

  return (
    <div className="reading">
      <JsonLd
        data={{
          '@context': 'https://schema.org',
          '@graph': [
            {
              '@type': 'Event',
              name: programme.title,
              description: summariseText(programme.description, 240),
              startDate: programme.startDate,
              endDate: programme.endDate,
              url: eventUrl,
              ...(programme.posterUrl ? { image: media(programme.posterUrl) } : {}),
              location: {
                '@type': 'Place',
                name: programme.venue,
                ...(site ? { address: site.location } : {}),
              },
              organizer: { '@type': 'Organization', name: 'HeritageTrail', url: PUBLIC_SITE_URL },
            },
            {
              '@type': 'BreadcrumbList',
              itemListElement: [
                { '@type': 'ListItem', position: 1, name: 'Home', item: `${PUBLIC_SITE_URL}/` },
                { '@type': 'ListItem', position: 2, name: 'Events', item: `${PUBLIC_SITE_URL}/events` },
                { '@type': 'ListItem', position: 3, name: programme.title, item: eventUrl },
              ],
            },
          ],
        }}
      />

      <nav className="breadcrumbs" aria-label="Breadcrumb">
        <ol>
          <li><Link href="/">Home</Link></li>
          <li><Link href="/events">Events</Link></li>
          <li aria-current="page">{programme.title}</li>
        </ol>
      </nav>

      <p className="eyebrow">{programmeLabel(programme.type)}</p>
      <h1>{programme.title}</h1>

      {programme.posterUrl && (
        <figure className={styles.poster}>
          <Image
            src={media(programme.posterUrl)}
            alt={programme.title}
            width={1680}
            height={720}
            sizes="(max-width: 900px) 100vw, 80vw"
            unoptimized={/^https?:/.test(programme.posterUrl)}
          />
        </figure>
      )}

      <div className={styles.layout}>
        <article>
          <h2>About this programme</h2>
          <p>{programme.description}</p>

          {/* The itinerary as a numbered list: one step per line in the admin console. */}
          {programme.itinerary.length > 0 && (
            <>
              <h2>The itinerary</h2>
              <ol>
                {programme.itinerary.map((step: string, at: number) => <li key={at}>{step}</li>)}
              </ol>
            </>
          )}

          {/* The place the programme starts from, linking to its site page. */}
          {site && (
            <>
              <h2>The site</h2>
              <Link href={`/sites/${site.slug}`} className={styles.siteLink}>
                {site.images[0] && (
                  <Image
                    src={media(site.images[0])}
                    alt=""
                    width={640}
                    height={360}
                    sizes="(max-width: 900px) 100vw, 40vw"
                    unoptimized={/^https?:/.test(site.images[0])}
                  />
                )}
                <strong>{site.name}</strong>
              </Link>
              <p>{site.location}</p>
            </>
          )}
        </article>

        <aside>
          <h2 className={styles.asideTitle}>What to know</h2>
          <ul>
            <li>Starts: {starts}</li>
            <li>Ends: {ends}</li>
            <li>Clock: local time at the venue ({clock.zone}, {clock.offset})</li>
            <li>Venue: {programme.venue}</li>
            {site && <li>Site: {site.name}</li>}
            {programme.guideName && <li>Guide: {programme.guideName}</li>}
            {site && site.facts.slice(0, 2).map((fact: string, at: number) => <li key={`fact-${at}`}>{fact}</li>)}
          </ul>
          {/* "USER: can send the interest to take part in the upcoming programmes." */}
          <InterestButton slug={programme.slug} startDate={programme.startDate} />
        </aside>
      </div>
      <RelatedPhotographs kind="event" id={programme.id} />
    </div>
  );
}
