import RelatedStories from '@/components/RelatedStories';
// Site detail page (/sites/{slug}). Server-rendered dynamically so admin updates appear immediately.
import type { Metadata } from 'next';
import Stage from '@/components/stage/Stage';
import NextPage from '@/components/stage/NextPage';
import Sections from '@/components/stage/Sections';
import SiteStory, { Chapter, hasCulture } from '@/features/sites/components/SiteStory';
import SitePhotographs from '@/features/sites/components/SitePhotographs';
import { ApiError } from '@/lib/api/http';
import { media } from '@/lib/media';
import { getCachedGuide } from '@/lib/api/server-cache';
import { cookies } from 'next/headers';
import { notFound } from 'next/navigation';
import { AUTH_COOKIE_NAME } from '@/lib/domain-contracts';
import InviteForm from '@/features/sites/components/InviteForm';
import ProgrammeList from '@/features/events/components/ProgrammeList';
import { groupEvents } from '@/features/events/lib/event-status';
import { siteKey, stagePhotos } from '@/features/sites/lib/stage-photos';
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
  const programmes = [...ongoing, ...upcoming, ...past];
  const photos = stagePhotos(site);
  const count = Object.keys(photos).length;
  const next = related[0];
  const nextKey = next && siteKey(next.slug);

  const cover = coverImage(site);
  const siteUrl = `${PUBLIC_SITE_URL}/sites/${site.slug}`;
  const hasTicket = (await cookies()).has(AUTH_COOKIE_NAME);

  return (
    <>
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

      <Stage photos={photos} chapters={count > 1} cover={<><h1>{site.name}</h1><p>{site.location}</p></>}>
        <Sections label="In this guide" title={site.name} items={[
          { id: 'history', name: 'History' },
          { id: 'architecture', name: 'Architecture' },
          ...(hasCulture(site) ? [{ id: 'culture', name: 'Culture' }] : []),
          { id: 'visit', name: 'Location' },
          { id: 'share', name: 'Invite' },
          ...(count ? [{ id: 'photographs', name: 'Photos' }] : []),
        ]} />
        <SiteStory site={site} photos={count} />
        {/* Where it is, practical advice, the programmes that take place here, and the invitation. */}
        <Chapter site={site} id="visit" title="Location" photo={0} photos={count}>
          <p className="lead-line">{site.location}</p>
          <ul className="facts">
            {site.facts.map(fact => <li key={fact}>{fact}</li>)}
            {site.guideName && <li>Guide: {site.guideName}</li>}
          </ul>
          {site.lat != null && site.lon != null && (
            <p><a className="btn" href={locationMapUrl(site.lat, site.lon)}>View on map</a></p>
          )}
          {programmes.length > 0 && <>
            <h3>Programmes here</h3>
            <ProgrammeList events={programmes} photographed={false} />
          </>}
          <section id="share" aria-labelledby="share-title">
            <h3 id="share-title">Invite a friend</h3>
            <InviteForm key={site.id} slug={site.slug} siteName={site.name} hasTicket={hasTicket} />
          </section>
        </Chapter>
        <RelatedStories site={site.slug} />
      </Stage>
      <SitePhotographs site={site} />
      {next && <NextPage href={'/sites/' + next.slug} label={'Next: ' + next.location} name={next.name}
        photoKey={nextKey} photo={stagePhotos(next, 1)[nextKey]} />}
    </>
  );
}
