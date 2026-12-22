import { Fragment, type CSSProperties, type ReactNode } from 'react';
import PublicationImage from '@/components/ui/PublicationImage';
import type { Site } from '@/lib/api/contracts';
import { coverSizes, imageProps } from '@/lib/media';
import { sitePhotos, type SitePhoto } from '@/features/sites/lib/site-photos';
import ReadingText from '@/features/sites/components/ReadingText';
import SiteFilm from './SiteFilm';
import { filmDetails } from '../lib/films';
import styles from './SiteStory.module.css';

// Every guide uses the same sections, including places created after installation.
export default function SiteStory({ site, children }: { site: Site; children: ReactNode }) {
  const [cover, history, architecture, ...album] = sitePhotos(site);
  const scale = site.name.length <= 9 ? 'large' : site.name.length <= 16 ? 'medium' : 'small';
  const culture = site.culturalBackground || site.story || site.quote || (site.video && site.video !== site.explainerVideo);
  const chapters = [
    { id: 'history', image: history, name: 'History', text: site.historicalBackground, more: 'Full history' },
    { id: 'architecture', image: architecture, name: 'Architecture and significance', text: site.architectureSignificance, more: 'Architectural details' },
  ];
  return (
    <article id="top" className={styles.story}>
      <header className={styles.cover} data-size={scale}>
        {cover && <div className={styles.landscape}>
          <PublicationImage {...imageProps(cover.src)} fill priority fetchPriority="high"
            sizes={coverSizes} alt={cover.alt ?? site.name + ", " + site.location}
            style={{ '--focus': cover.focus, '--mobile': cover.mobile } as CSSProperties} />
        </div>}
        <div className={styles.title}>
          <p className={styles.label}>{site.location} · {site.category}</p>
          <h1>{site.name}</h1>
        </div>
      </header>
      {children}
      <div id="origins" className={styles.walk} data-paired={!!architecture}>
        {chapters.map(({ id, name, text, more, image }) => (
          <Fragment key={id}>
            {image && <div className={styles.photo}>
              <GuidePhoto image={image} fallback={site.name + " — " + name} />
            </div>}
            <section className={styles.copy} id={id} aria-labelledby={id + '-title'}>
              <h2 id={id + '-title'}>{name}</h2>
              <ReadingText text={text} label={more} />
              {id === 'architecture' && site.explainerVideo && (
                <SiteFilm path={site.explainerVideo} film={filmDetails(site.explainerVideo)} name={site.name} />
              )}
              {id === 'history' && site.timeline.length > 0 && (
                <details id="timeline">
                  <summary>Timeline</summary>
                  <ol className={styles.timeline}>
                    {site.timeline.map(point => (
                      <li key={point.year + point.text}>
                        <strong>{point.year}</strong> {point.text}
                      </li>
                    ))}
                  </ol>
                </details>
              )}
            </section>
          </Fragment>
        ))}
      </div>
      {(culture || album.length > 0) && (
        <section id="culture" className={styles.culture}
          aria-label={culture ? 'Culture' : 'Photographs of ' + site.name}>
          {culture && <div className={styles.copy}>
            <h2 id="culture-title">Culture</h2>
            {site.culturalBackground && <ReadingText text={site.culturalBackground} label="Cultural background" />}
            {site.video && site.video !== site.explainerVideo && <SiteFilm path={site.video} film={filmDetails(site.video)} name={site.name} />}
            {site.story && <p className={styles.storyNote}>{site.story}</p>}
            {site.quote && (
              <blockquote className={styles.quote}>
                <p>“{site.quote.text}”</p>
                <cite>{site.quote.source}</cite>
              </blockquote>
            )}
          </div>}
          {album.map(image => (
            <div className={styles.plate} key={image.src}>
              <GuidePhoto image={image} fallback={site.name + ", " + site.location} />
            </div>
          ))}
        </section>
      )}
      {!!site.photoNotes?.length && (
        <section className={styles.credits} aria-label="Photograph credits">
          <h2>Photograph credits</h2>
          {site.photoNotes.map(note => <p key={note.url}>
            <strong>{note.description}</strong> &middot; {note.credit} &middot; {note.source}
          </p>)}
        </section>
      )}
    </article>
  );
}

// A photograph can move between chapters when staff change the cover.
function GuidePhoto({ image, fallback }: { image: SitePhoto; fallback: string }) {
  return <PublicationImage {...imageProps(image.src)} alt={image.alt ?? fallback} fill
    sizes="(max-width: 800px) 90vw, 42vw"
    style={{ objectPosition: image.focus, objectFit: image.contain ? 'contain' : 'cover' }} />;
}
