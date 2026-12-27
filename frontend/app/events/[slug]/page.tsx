import RelatedStories from '@/components/RelatedStories';
// Programme page (/events/{slug}): when and where, taking part, what it is about, and its route step by step.
// It ends in the guide of the place.
import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import JsonLd from '@/components/seo/JsonLd';
import Details, { type Detail } from '@/components/stage/Details';
import NextPage from '@/components/stage/NextPage';
import Years from '@/components/stage/Years';
import Stage from '@/components/stage/Stage';
import Person from '@/features/about/components/Person';
import { teamMember } from '@/features/about/lib/team';
import InterestButton from '@/features/events/components/InterestButton';
import RouteMap, { hasRouteMap } from '@/features/events/components/RouteMap';
import { eventStatus, isClosed } from '@/features/events/lib/event-status';
import { eventClock, eventDateTime, programmeTime } from '@/features/events/lib/event-time';
import { eventTypeLabel } from '@/features/events/lib/event-types';
import { itineraryStep } from '@/features/events/lib/itinerary';
import { programmeStage } from '@/features/events/lib/programme-stage';
import { siteKey, stagePhotos } from '@/features/sites/lib/stage-photos';
import type { EventItem } from '@/lib/api/contracts';
import { ApiError } from '@/lib/api/http';
import { getCachedEvent, getCachedGuide, organisation } from '@/lib/api/server-cache';
import { media } from '@/lib/media';
import { PUBLIC_SITE_URL, summariseText } from '@/lib/seo';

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

  let event: EventItem;
  try {
    event = await getCachedEvent(slug);
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) notFound();
    throw error;
  }

  const { site } = event;
  // The guide gives the photographs of the place. The programme stays readable without them.
  const place = site && await getCachedGuide(site.slug).then(guide => guide.site).catch(() => undefined);
  const { photos, photoOf } = programmeStage(event, place);

  const guide = event.guideName && teamMember((await organisation()).about, event.guideName);

  // Times are printed in the clock of the venue, whatever the visitor's own zone is.
  const localTime = (iso: string) => programmeTime(iso, event.startDate, event.timeZone);
  const clock = eventClock(event.startDate, event.timeZone);
  const date = `${clock.weekday}, ${clock.day} ${clock.month} ${clock.year}`;
  const status = eventStatus(event);
  const over = isClosed(status);
  const meeting = event.meetingDate ?? event.startDate;
  const where = [event.venue, site?.location].filter(Boolean).join(', ');
  const directions = 'https://www.google.com/maps/dir/?api=1&destination=' + encodeURIComponent(where);
  const calendarTime = (iso: string) => new Date(iso).toISOString().replace(/[-:]/g, '').slice(0, 15) + 'Z';
  const calendar = 'https://calendar.google.com/calendar/render?' + new URLSearchParams({
    action: 'TEMPLATE', text: event.title, location: where, dates: calendarTime(meeting) + '/' + calendarTime(event.endDate),
  });
  const details: Detail[] = [
    ['Date', <time key="date" dateTime={event.startDate}>{date}</time>],
    ['Time', `${clock.time} to ${localTime(event.endDate)} (${clock.offset})`],
    ...(event.meetingDate ? [['Meet at', <time key="meet" dateTime={event.meetingDate}>{localTime(event.meetingDate)}</time>] satisfies Detail] : []),
    // Registration normally closes when the group meets. Another moment has to be said.
    ...(!over && event.registrationClosesAt && Date.parse(event.registrationClosesAt) !== Date.parse(meeting)
      ? [['Register by', eventDateTime(event.registrationClosesAt, event.timeZone)] satisfies Detail] : []),
    [event.meetingDate ? 'Meeting point' : 'Venue', over ? event.venue
      : <a key="venue" href={directions} target="_blank" rel="noopener noreferrer"><span className="sr-only">Directions to </span>{event.venue}</a>],
    ...(event.guideName ? [['Guide', guide && guide.picture ? <Person key="guide" name={guide.title} picture={guide.picture} /> : event.guideName] satisfies Detail] : []),
  ];
  const [lead, ...more] = event.description.split('\n').map(text => text.trim()).filter(Boolean);
  const steps = event.itinerary.map((step, at) => {
    const { time, text } = itineraryStep(step);
    return { title: time ?? text, text: time ? text : '', photo: photoOf(at) };
  });
  const placeKey = site && siteKey(site.slug);
  const eventUrl = `${PUBLIC_SITE_URL}/events/${event.slug}`;

  return (
    <>
      <JsonLd
        data={{
          '@context': 'https://schema.org',
          '@graph': [
            {
              '@type': 'Event',
              ...(event.cancelled ? { eventStatus: 'https://schema.org/EventCancelled' } : {}),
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

      <Stage photos={photos} cover={<>
        <h1>{event.title}</h1>
        <p>{status === 'cancelled' && 'Cancelled. '}{eventTypeLabel(event.type)}, {status === 'past' && (event.finished ? 'held ' : 'scheduled for ')}{date}{!over && ', ' + clock.time}</p>
      </>}>
        <section className="chapter" aria-label="Date, place and registration">
          {event.cancelled && <p className="form-error" role="status"><strong>This programme has been cancelled.</strong> {event.cancelReason}</p>}
          {status === 'past' && !event.finished && <p>Scheduled time has passed. Awaiting confirmation from the organiser.</p>}
          <Details items={details} />
          {!event.cancelled && <InterestButton key={event.slug + event.attendanceVersion} programme={`${event.title}, ${date} at ${clock.time} (${clock.offset})`} slug={event.slug} startDate={event.startDate}
            closesAt={event.registrationClosesAt ?? event.startDate} attendanceVersion={event.attendanceVersion} over={over}
            meeting={`Come to ${event.venue} at ${localTime(meeting)}.`} calendar={calendar} />}
        </section>
        <section className="chapter" aria-label="About this programme">
          <p className="lead-line">{lead}</p>
          {more.map((text, at) => <p key={at}>{text}</p>)}
        </section>
        {steps.length > 0 && (
          <section className="chapter" id="route" aria-labelledby="route-title">
            <h2 id="route-title">{event.type === 'walk' ? 'The route' : 'The programme'}</h2>
            {hasRouteMap(site?.slug, event.itinerary) && <RouteMap />}
            <Years items={steps} />
          </section>
        )}
        {event.finished && <RelatedStories event={event.slug} />}
      </Stage>
      {site && <NextPage href={'/sites/' + site.slug} label="Read the guide" name={site.name}
        photoKey={placeKey} photo={place && stagePhotos(place, 1)[placeKey!]} />}
    </>
  );
}
