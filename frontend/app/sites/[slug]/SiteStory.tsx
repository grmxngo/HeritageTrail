import { Fragment, type CSSProperties } from 'react';
import Image from 'next/image';
import type { Site } from '@/lib/api/contracts';
import { coverSizes, imageProps } from '@/lib/media';
import type { artDirection } from '@/features/sites/lib/direction';
import ReadingText from '@/features/sites/components/ReadingText';
import SiteFilm from './SiteFilm';
import { filmDetails } from '@/features/sites/films';
import styles from './story.module.css';

function Seal({ mark, category, alhambra }: { mark?: string; category: string; alhambra: boolean }) {
  return (
    <svg className={styles.seal} viewBox="-80 -80 160 160" fill="none" stroke="currentColor"
      aria-hidden="true">
      <defs>
        <path id="seal-top" d="M-55 0a55 55 0 0 1 110 0" />
        <path id="seal-bottom" d="M-64 0a64 64 0 0 0 128 0" />
      </defs>
      <circle r="74" /><circle r="47" />
      <g fill="currentColor" stroke="none" fontSize="11" letterSpacing="3" fontWeight="600" textAnchor="middle">
        <text><textPath href="#seal-top" startOffset="50%">{alhambra ? 'WORLD HERITAGE' : 'HERITAGE TRAIL'}</textPath></text>
        <text><textPath href="#seal-bottom" startOffset="50%">{alhambra ? 'SINCE 1984' : category.toUpperCase()}</textPath></text>
        <path d="M-60 2l3 5-3 5-3-5zM60 2l3 5-3 5-3-5z" />
      </g>
      {mark ? <path d={mark} strokeWidth="1.45" strokeLinejoin="round" /> : Array.from({ length: 8 }, (_, i) => (
        <path key={i} transform={`rotate(${i * 45})`} d="M0-40 11-26 8-18 0-10-8-18-11-26ZM0-40V-21L-8-18M0-21L8-18 22-22 18-8" />
      ))}
    </svg>
  );
}

function Title({ children }: { children: string }) {
  const split = children.lastIndexOf(' ') + 1;
  return <>{children.slice(0, split)}<em>{children.slice(split)}</em></>;
}

type Direction = ReturnType<typeof artDirection>;

function Cover({ site, direction }: { site: Site; direction: Direction }) {
  const { cover, art, original } = direction;
  const scale = site.name.length <= 9 ? 'large' : site.name.length <= 16 ? 'medium' : 'small';
  return (
    <header className={styles.cover} data-size={scale}>
      {cover && <div className={styles.landscape}>
        <Image {...imageProps(cover)} fill priority fetchPriority="high" sizes={coverSizes} alt={direction.captions.get(cover) ?? `${site.name}, ${site.location}`}
          style={{ '--focus': original ? art.focus : 'center', '--mobile': original ? art.mobile ?? art.focus : 'center' } as CSSProperties} />
      </div>}
      <div className={`${styles.title} cover-type`}>
        <p className={styles.label}>{site.location}<span className="sr-only"> · {site.category}</span></p>
        <h1>{site.name}</h1>
      </div>
      <Seal mark={art.mark} category={site.category} alhambra={site.slug === 'alhambra'} />
    </header>
  );
}

export default function SiteStory({ site, direction }: { site: Site; direction: Direction }) {
  const { art, rest } = direction;
  const [history, architecture, ...album] = rest;
  const culture = site.culturalBackground || site.story || site.quote || (site.video && site.video !== site.explainerVideo);
  const chapters = [
    { id: 'history', image: history, name: 'History', text: site.historicalBackground, more: 'Full history' },
    { id: 'architecture', image: architecture, name: 'Architecture', text: site.architectureSignificance, more: 'Architectural details' },
  ];
  return (
    <article id="top" className={styles.story} data-site={site.slug}
      style={{ '--tone': art.ink, '--paper': art.paper } as CSSProperties}>
      <Cover site={site} direction={direction} />
      <div id="origins" className={styles.walk} data-paired={!!architecture}>
        {chapters.map(({ id, name, text, more, image }, index) => (
          <Fragment key={id}>
            {image && <div className={styles.photo}>
              <Image {...imageProps(image)} fill sizes="(max-width: 800px) 90vw, 42vw"
                alt={direction.captions.get(image) ?? `${site.name} in ${site.location} — ${name.toLowerCase()}`} />
            </div>}
            <section className={styles.copy} id={id} aria-labelledby={id + '-title'}>
              {art.photos.length > 0 && <span className={styles.label}>0{index + 1} &nbsp; / &nbsp; {name}</span>}
              <h2 id={id + '-title'}><Title>{art.titles[index]}</Title></h2>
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
            {art.photos.length > 0 && <span className={styles.label}>03 &nbsp; / &nbsp; Culture</span>}
            <h2 id="culture-title"><Title>{art.titles[2]}</Title></h2>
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
          {album.map((image, i) => (
            <div className={styles.plate} key={image}>
              <Image {...imageProps(image)} alt={direction.captions.get(image) ?? `${site.name} (${site.location}) — photograph ${i + 4}`}
                fill sizes="(max-width: 800px) 90vw, 42vw" />
            </div>
          ))}
        </section>
      )}
    </article>
  );
}
