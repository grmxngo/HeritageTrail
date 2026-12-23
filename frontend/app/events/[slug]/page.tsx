import RelatedPhotographs from '@/features/gallery/components/RelatedPhotographs';
// Programme detail page: /events/{slug}. Shows what the programme is, its itinerary step by step, the site it
// takes place at, the facts a visitor needs (start, end, venue, guide), and the button to register interest.
import styles from './page.module.css';
import type { Metadata } from 'next';
import PublicationImage from '@/components/ui/PublicationImage';
import type { EventItem } from '@/lib/api/contracts';
import { ApiError } from '@/lib/api/http';
import { imageProps, media } from '@/lib/media';
import { getCachedEvent } from '@/lib/api/server-cache';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import Programme from './Programme';
import JsonLd from '@/components/seo/JsonLd';
import { PUBLIC_SITE_URL, summariseText } from '@/lib/seo';
import { eventTypeLabel } from '@/features/events/lib/event-types';
import { routePhotos } from '@/features/events/lib/route-photos';
import { eventClock, eventDate, eventDateTime, programmeTime } from '@/features/events/lib/event-time';

// The browser tab and social shares show the programme's title, description and poster.
export async function generateMetadata({ params }: { params: Promise<{ slug: string }> }): Promise<Metadata> {
  const { slug } = await params;
  const event: EventItem | null = await getCachedEvent(slug).catch(() => null);
  if (!event) return { title: 'Programme' };

  const description = summariseText(event.description);
  const canonical = `/events/${event.slug}`;
  return {
    title: event.title,
    description,
    alternates: { canonical },
    openGraph: {
      title: `${event.title} | HeritageTrail`,
      description,
      type: 'article',
      url: canonical,
      ...(event.posterUrl ? { images: [{ url: media(event.posterUrl), alt: event.title }] } : {}),
    },
  };
}

export const dynamic = 'force-dynamic';

export default async function EventDetail({ params }: { params: Promise<{ slug: string }> }) {
  const { slug } = await params;

  // 1. Read the programme (deduplicated via React cache), including its optional site.
  let event: EventItem;
  try {
    event = await getCachedEvent(slug);
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) notFound();
    throw error;
  }

  const { site } = event;

  // 2. Times are printed in the clock of the venue, whatever the visitor's own zone is.
  const walk = event.type === 'walk';
  const clock = eventClock(event.startDate, event.timeZone);
  const starts = walk ? clock.time : eventDateTime(event.startDate, event.timeZone);
  const localTime = (iso: string) => programmeTime(iso, event.startDate, event.timeZone);
  const closes = event.registrationClosesAt ?? event.startDate;
  const minutes = Math.round((Date.parse(event.endDate) - Date.parse(event.startDate)) / 60000);
  const directions = 'https://www.google.com/maps/dir/?api=1&destination=' +
    encodeURIComponent([event.venue, site?.location].filter(Boolean).join(', '));
  const zone = 'Local time · ' + clock.zone.replaceAll('_', ' ');
  const eventUrl = `${PUBLIC_SITE_URL}/events/${event.slug}`;

  return (
    <div className={`reading ${styles.programme} ${walk ? styles.walk : ''}`}>
      <JsonLd
        data={{
          '@context': 'https://schema.org',
          '@graph': [
            {
              '@type': 'Event',
              name: event.title,
              description: summariseText(event.description, 240),
              startDate: event.startDate,
              endDate: event.endDate,
              url: eventUrl,
              ...(event.posterUrl ? { image: media(event.posterUrl) } : {}),
              location: {
                '@type': 'Place',
                name: event.venue,
                ...(site ? { address: site.location } : {}),
              },
              organizer: { '@type': 'Organization', name: 'HeritageTrail', url: PUBLIC_SITE_URL },
            },
            {
              '@type': 'BreadcrumbList',
              itemListElement: [
                { '@type': 'ListItem', position: 1, name: 'Home', item: `${PUBLIC_SITE_URL}/` },
                { '@type': 'ListItem', position: 2, name: 'Events', item: `${PUBLIC_SITE_URL}/events` },
                { '@type': 'ListItem', position: 3, name: event.title, item: eventUrl },
              ],
            },
          ],
        }}
      />

      {!walk && <p className="eyebrow">{eventTypeLabel(event.type)}</p>}
      <h1>{event.title}</h1>

      <Programme event={event} key={event.slug + event.attendanceVersion}
        views={routePhotos(event)}
        initialTime={Date.now()}
        gallery={<RelatedPhotographs kind="event" id={event.id} />}
        deadline={walk && <span>by <time dateTime={closes}>{localTime(closes)}</time></span>}
        walkDetails={walk && <>
          <p>{event.description}</p>
          <p>
            {site && <><Link href={'/sites/' + site.slug}>{site.name}</Link> · {site.location}<br /></>}
            {minutes % 60 ? minutes + ' min' : minutes === 60 ? '1 hour' : minutes / 60 + ' hours'}
            {event.guideName && ' · Led by ' + event.guideName}
            <br />{zone}
          </p>
        </>}
        facts={<>
          <h2 className={styles.asideTitle}>
            {walk ? <>
              <time dateTime={event.startDate}>{clock.weekday}, {eventDate(event.startDate, event.timeZone)}</time>
              <small title={zone}>{clock.offset}</small>
            </> : 'Time and venue'}
          </h2>
          <ul>
            <li className={styles.schedule}>
              {walk && <svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="9.5"/><path d="M12 6v6l4 2"/></svg>}
              {event.meetingDate && <strong>Meet at <time dateTime={event.meetingDate}>{localTime(event.meetingDate)}</time>
                {!walk && closes === event.meetingDate && ' · Registration closes then'}</strong>}
              <span>{walk ? 'Walk' : 'Starts'} <time dateTime={event.startDate}>{starts}</time> – <time dateTime={event.endDate}>{localTime(event.endDate)}</time></span>
            </li>
            {walk ? <li className={styles.venue}>
              <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M20 10c0 5-8 12-8 12S4 15 4 10a8 8 0 1 1 16 0Z"/><circle cx="12" cy="10" r="2.7"/></svg>
              <a href={directions} target="_blank" rel="noopener noreferrer">
                <span className="sr-only">Directions to </span>{event.venue} ↗
              </a>
            </li> : <>
              <li>{zone} ({clock.offset})</li>
              {event.venue !== site?.name && <li>{event.venue}</li>}
              {site && <li><Link href={'/sites/' + site.slug}>{site.name}</Link> · {site.location}</li>}
            </>}
            {!walk && event.guideName && <li>Guide: {event.guideName}</li>}
          </ul>
          {!walk && <a className="text-link" target="_blank" rel="noopener noreferrer" href={directions}>
            Directions to meeting point ↗
          </a>}
        </>}>
          {event.posterUrl && (
            <figure className={`${styles.poster} chapter-entry`}>
              <PublicationImage
                {...imageProps(event.posterUrl)}
                alt={event.title}
                priority
                fetchPriority="high"
                width={1680}
                height={720}
                sizes="(max-width: 900px) 100vw, 60vw"
              />
            </figure>
          )}
      </Programme>
    </div>
  );
}
