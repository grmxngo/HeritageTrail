import type { ReactNode } from 'react';
import type { Site } from '@/lib/api/contracts';
import { Years } from '@/components/stage/parts';
import { siteKey } from '@/features/sites/lib/stage-photos';
import ReadingText from '@/features/sites/components/ReadingText';
import SiteFilm from './SiteFilm';
import { filmDetails } from '../lib/films';
import styles from './SiteStory.module.css';

// The Culture section can also hold a legend, a quotation or a film.
export function hasCulture(site: Site) {
  return !!(site.culturalBackground || site.story || site.quote || (site.video && site.video !== site.explainerVideo));
}

// One section of a guide. It brings its own photograph, or the last one when the place has fewer.
export function Chapter({ site, id, title, photo, photos, children }: {
  site: Site; id: string; title: string; photo: number; photos: number; children: ReactNode;
}) {
  return (
    <section className="chapter" id={id} aria-labelledby={id + '-title'} data-step=""
      data-photo={photos ? siteKey(site.slug, Math.min(photo, photos - 1)) : undefined}>
      <h2 id={id + '-title'}>{title}</h2>
      {children}
    </section>
  );
}

// History, architecture and culture. Every guide uses the same order, including places created after installation.
export default function SiteStory({ site, photos }: { site: Site; photos: number }) {
  const shared = { site, photos };
  return (
    <>
      <Chapter {...shared} id="history" title="Historical background" photo={1}>
        <ReadingText text={site.historicalBackground} lead />
        {site.timeline.length > 0 && (
          <Years items={site.timeline.map(({ year, text }) => ({ title: year, text }))} />
        )}
      </Chapter>
      <Chapter {...shared} id="architecture" title="Architecture and significance" photo={2}>
        <ReadingText text={site.architectureSignificance} lead />
        {site.explainerVideo && <SiteFilm path={site.explainerVideo} film={filmDetails(site.explainerVideo)} name={site.name} />}
      </Chapter>
      {hasCulture(site) && (
        <Chapter {...shared} id="culture" title="Culture" photo={3}>
          {site.culturalBackground && <ReadingText text={site.culturalBackground} lead />}
          {site.story && <p>{site.story}</p>}
          {site.video && site.video !== site.explainerVideo && <SiteFilm path={site.video} film={filmDetails(site.video)} name={site.name} />}
          {site.quote && (
            <blockquote className={styles.quote}>
              <p>“{site.quote.text}”</p>
              <cite>{site.quote.source}</cite>
            </blockquote>
          )}
        </Chapter>
      )}
    </>
  );
}
