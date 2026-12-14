import RelatedPhotographs from '@/features/gallery/components/RelatedPhotographs';
// Site detail page (/sites/{slug}). Server-rendered dynamically so admin updates appear immediately.
import styles from './page.module.css';
import type { Metadata } from 'next';
import Image from 'next/image';
import { ApiError } from '@/lib/api/http';
import { fetchSiteEvents, fetchSites, media } from '@/lib/api';
import { getCachedSite } from '@/lib/api/server-cache';
import type { Site } from '@/lib/api/contracts';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import InviteForm from '@/features/sites/components/InviteForm';
import SiteCard from '@/features/sites/components/SiteCard';
import ProgrammeCards from '@/features/events/components/ProgrammeCards';
import ReadingText from '@/features/sites/components/ReadingText';
import JsonLd from '@/components/seo/JsonLd';
import { locationMapUrl } from '@/lib/config';
import { PUBLIC_SITE_URL, summariseText } from '@/lib/seo';
import { coverImage, architectureImage } from '@/features/sites/lib/cover-image';
import siteFilms from '@/features/sites/site-films.json';

type FilmMeta = {
  summary: string;
  track?: { kind: 'subtitles' | 'captions'; src: string; srcLang: string; label: string; default?: boolean };
};

// The browser tab and social shares show the site's name, summary and cover photograph.
export async function generateMetadata({ params }: { params: Promise<{ slug: string }> }): Promise<Metadata> {
  const { slug } = await params;
  // An unknown address still gets a title; the page itself then shows the 404 page.
  const site = await getCachedSite(slug).catch(() => undefined);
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

  // 1. Read the site (deduplicated with generateMetadata via React cache), its category neighbours and events.
  let site: Site;
  let siteEvents: Awaited<ReturnType<typeof fetchSiteEvents>>;
  let categorySites: Awaited<ReturnType<typeof fetchSites>>;
  try {
    site = await getCachedSite(slug);
    [siteEvents, categorySites] = await Promise.all([
      fetchSiteEvents(slug),
      fetchSites(`category=${encodeURIComponent(site.category)}&pageSize=6`),
    ]);
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) notFound();
    throw error;
  }

  // 2. Derive what the page shows.
  const orderedEvents = [...siteEvents].sort((a, b) => Date.parse(b.startDate) - Date.parse(a.startDate));
  // Up to three other sites of the same category.
  const related = categorySites.items
    .filter((item) => item.category === site.category && item.id !== site.id)
    .slice(0, 3);

  // Which photograph is the cover and which illustrates the architecture chapter (chosen per site in
  // photography.json); the remaining ones form the photograph strip.
  const cover = coverImage(site);
  const architecture = architectureImage(site);
  const gallery = site.images.filter((image) => image !== cover && image !== architecture);
  const explainerMeta = site.explainerVideo
    ? (siteFilms as Record<string, FilmMeta>)[site.explainerVideo]
    : undefined;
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

      <nav className="breadcrumbs" aria-label="Breadcrumb">
        <ol>
          <li><Link href="/">Home</Link></li>
          <li><Link href="/sites">Heritage sites</Link></li>
          <li aria-current="page">{site.name}</li>
        </ol>
      </nav>

      {/* Name and location — the first two fields of the brief's "Heritage Site Link". */}
      <header className={styles.title}>
        <p className="eyebrow">{site.category} · {site.location}</p>
        <h1>{site.name}</h1>
      </header>

      {cover && (
        <figure className={styles.hero}>
          <div className={styles.heroFrame}>
            <Image
              src={media(cover)}
              alt={site.name}
              fill
              priority
              sizes="100vw"
              unoptimized={/^https?:/.test(cover)}
            />
          </div>
        </figure>
      )}

      {/* Chapter links: one line navigation down the page. */}
      <nav className={styles.chapters} aria-label="Explore this heritage site">
        <a href="#history">History</a>
        <a href="#architecture">Architecture</a>
        {site.culturalBackground && <a href="#culture">Culture</a>}
        {site.timeline.length > 0 && <a href="#timeline">Timeline</a>}
        <a href="#visit">Location &amp; programmes</a>
        <a href="#share">Invite a friend</a>
      </nav>

      {/* Chapter 1 — Historical background, with the quotation beside it. */}
      <section id="history" className={styles.chapter} aria-labelledby="history-title">
        <div className={styles.chapterTitle}>
          <p className="eyebrow">The place in time</p>
          <h2 id="history-title">History</h2>
          {site.quote && (
            <blockquote className={styles.quote}>
              <p>{site.quote.text}</p>
              <cite>{site.quote.source}</cite>
            </blockquote>
          )}
        </div>
        <div className={styles.prose}>
          {/* The first sentence stands; the rest opens on demand, so the page stays calm. */}
          <ReadingText text={site.historicalBackground} label="Read the full history" />
        </div>
      </section>

      {/* Chapter 2 — Architecture and significance, beside a detail photograph. */}
      <section id="architecture" className={styles.architecture} aria-labelledby="architecture-title">
        {architecture && (
          <figure className={styles.detailPhoto}>
            <Image
              src={media(architecture)}
              alt={`Architectural detail of ${site.name} in ${site.location}`}
              fill
              sizes="(max-width: 800px) 100vw, 55vw"
              unoptimized={/^https?:/.test(architecture)}
            />
          </figure>
        )}
        <div className={styles.prose}>
          <p className="eyebrow">Look closer</p>
          <h2 id="architecture-title">Architecture &amp; significance</h2>
          <ReadingText text={site.architectureSignificance} label="Read about the architecture" />
        </div>
      </section>

      {/* Chapter 3 — Cultural background ("a living culture"), with the site's legend folded away below it. */}
      {site.culturalBackground && (
        <section id="culture" className={styles.chapter} aria-labelledby="culture-title">
          <div className={styles.chapterTitle}>
            <p className="eyebrow">Still lived</p>
            <h2 id="culture-title">A living culture.</h2>
          </div>
          <div className={styles.prose}>
            <ReadingText text={site.culturalBackground} label="Read about the cultural background" />
            {site.story && (
              <details>
                <summary>The story</summary>
                <p>{site.story}</p>
              </details>
            )}
          </div>
        </section>
      )}

      {/* Further photographs of the place. */}
      {gallery.length > 0 && (
        <section className={styles.gallery} aria-label={'Photographs of ' + site.name}>
          {gallery.map((image, index) => (
            <figure key={image}>
              <div className={styles.galleryFrame}>
                <Image
                  src={media(image)}
                  alt={`${site.name} (${site.location}) — photograph ${index + 3}`}
                  fill
                  sizes="(max-width: 700px) 100vw, 50vw"
                  unoptimized={/^https?:/.test(image)}
                />
              </div>
            </figure>
          ))}
        </section>
      )}

      {/* Timeline: dated milestones from the site's record. */}
      {site.timeline.length > 0 && (
        <section id="timeline" className={styles.chapter} aria-labelledby="timeline-title">
          <div className={styles.chapterTitle}>
            <p className="eyebrow">Through the centuries</p>
            <h2 id="timeline-title">A living history.</h2>
          </div>
          <ol className={styles.timeline}>
            {site.timeline.map((point) => (
              <li key={point.year + point.text} data-timeline-item>
                <span>{point.year}</span>
                <p>{point.text}</p>
              </li>
            ))}
          </ol>
        </section>
      )}

      {/* Films: nothing downloads until the visitor opens one. */}
      {(site.video || site.explainerVideo) && (
        <div className={styles.mediaStudies}>
          {site.video && (
            <details>
              <summary>View photographic study</summary>
              <video
                controls
                preload="none"
                poster={media(site.video.replace(/\.webm$/, '-poster.jpg'))}
                src={media(site.video)}
              >
                <track kind="captions" src="/assets/captions/site-study.vtt" srcLang="en" label="English captions" default />
              </video>
            </details>
          )}
          {site.explainerVideo && (
            <details>
              <summary>{explainerMeta?.summary ?? 'Site footage'}</summary>
              <video
                controls
                preload="none"
                poster={cover ? media(cover) : undefined}
                src={media(site.explainerVideo)}
              >
                {explainerMeta?.track && (
                  <track
                    kind={explainerMeta.track.kind}
                    src={explainerMeta.track.src}
                    srcLang={explainerMeta.track.srcLang}
                    label={explainerMeta.track.label}
                    default={explainerMeta.track.default}
                  />
                )}
              </video>
            </details>
          )}
        </div>
      )}

      {/* Location, facts, and the programmes that take place here. */}
      <section id="visit" className={styles.visit} aria-labelledby="visit-title">
        <div className={styles.chapter}>
          <div className={styles.chapterTitle}>
            <p className="eyebrow">Find your way</p>
            <h2 id="visit-title">{site.location}</h2>
            {site.lat != null && site.lon != null && (
              <a className="btn" href={locationMapUrl(site.lat, site.lon)}>View on map</a>
            )}
          </div>
          <ul className={styles.facts}>
            {site.isAssociated && (
              <li>Other heritage location — associated with the organisation</li>
            )}
            {site.facts.map((fact) => (
              <li key={fact}>{fact}</li>
            ))}
            {site.guideName && <li>Guide: {site.guideName}</li>}
          </ul>
        </div>
        {orderedEvents.length > 0 && (
          <>
            <h3>Programmes at this site</h3>
            <ProgrammeCards events={orderedEvents} sites={[site]} />
          </>
        )}
      </section>

      {/* "USER: can send mail to invite other friends to explore the heritage site." */}
      <section id="share" className={styles.chapter} aria-labelledby="share-title">
        <div className={styles.chapterTitle}>
          <h2 id="share-title">Bring someone into the story.</h2>
          <p>Send this place to a friend.</p>
        </div>
        <InviteForm slug={site.slug} siteName={site.name} />
      </section>

      <RelatedPhotographs kind="site" id={site.id} />
      {/* More places of the same kind. */}
      {related.length > 0 && (
        <section className={styles.related} aria-labelledby="related-title">
          <h2 id="related-title">More {site.category.toLowerCase()} to explore</h2>
          <div className="cards">
            {related.map((item) => (
              <SiteCard key={item.id} site={item} />
            ))}
          </div>
        </section>
      )}
    </div>
  );
}
