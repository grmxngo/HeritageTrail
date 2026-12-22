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
import InterestButton from '@/features/events/components/InterestButton';
import JsonLd from '@/components/seo/JsonLd';
import { PUBLIC_SITE_URL, summariseText } from '@/lib/seo';
import { eventTypeLabel } from '@/features/events/lib/event-types';
import { eventClock, eventDateTime } from '@/features/events/lib/event-time';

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
  const starts = eventDateTime(event.startDate, event.timeZone);
  const end = eventClock(event.endDate, event.timeZone);
  const clock = eventClock(event.startDate, event.timeZone);
  const ends = clock.day === end.day && clock.month === end.month && clock.year === end.year
    ? end.time : eventDateTime(event.endDate, event.timeZone);
  const eventUrl = `${PUBLIC_SITE_URL}/events/${event.slug}`;

  return (
    <div className={`reading ${styles.programme}`}>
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

      <p className="eyebrow">{eventTypeLabel(event.type)}</p>
      <h1>{event.title}</h1>

      <div className={styles.layout}>
        <aside>
          <h2 className={styles.asideTitle}>Time and venue</h2>
          <ul>
            {event.meetingDate && (
              <li><strong>Meet at <time dateTime={event.meetingDate}>{eventClock(event.meetingDate, event.timeZone).time}</time></strong> · Registration closes then</li>
            )}
            <li>Starts <time dateTime={event.startDate}>{starts}</time> – <time dateTime={event.endDate}>{ends}</time></li>
            <li>Local time · {clock.zone.replaceAll('_', ' ')} ({clock.offset})</li>
            {event.venue !== site?.name && <li>{event.venue}</li>}
            {site && <li><Link href={'/sites/' + site.slug}>{site.name}</Link> · {site.location}</li>}
            {event.guideName && <li>Guide: {event.guideName}</li>}
          </ul>
          <InterestButton attendanceVersion={event.attendanceVersion} key={event.slug} slug={event.slug} startDate={event.startDate}
            closesAt={event.registrationClosesAt ?? event.startDate} />
        </aside>
        <article>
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

          <h2 className="sr-only">About this programme</h2>
          <p>{event.description}</p>

          {/* The itinerary as a numbered list: one step per line in the admin console. */}
          {event.itinerary.length > 0 && (
            <>
              <h2>The itinerary</h2>
              <ol className={styles.itinerary}>
                {event.itinerary.map((step: string, at: number) => <li key={at}>{step}</li>)}
              </ol>
            </>
          )}

          <RelatedPhotographs kind="event" id={event.id} />
        </article>
      </div>
    </div>
  );
}
