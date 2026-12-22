import { getImageProps } from 'next/image';
import PublicationImage from '@/components/ui/PublicationImage';
import type { Site } from '@/lib/api/contracts';
import { coverSizes, imageProps } from '@/lib/media';
import { coverImage } from '@/features/sites/lib/cover-image';
import art from '../home-art.json';
import styles from './HomeHero.module.css';

// Preload only the crop that matches the viewport.
const portrait = getImageProps({
  src: art.hero.mobile, alt: art.hero.alt, width: 320, height: 533, quality: 70,
}).props.src;

export default function HomeHero({ site, siteCount }: { site?: Site; siteCount: number }) {
  const cover = site && coverImage(site);
  // A removed source must also retire its two pre-rendered crops.
  const useCrops = site?.slug === art.siteSlug && site.images.includes(art.hero.source);
  return (
    <section className={styles.hero} aria-labelledby="home-title">
      {site && cover ? (
        <figure className={styles.feature}>
          {useCrops && <>
            <link rel="preload" as="image" media="(max-width: 700px)" href={portrait} fetchPriority="high" />
            <link rel="preload" as="image" media="(min-width: 701px)" href={art.hero.desktop} fetchPriority="high" />
          </>}
          <div className={styles.image}>
            <picture>
              {useCrops && <source media="(max-width: 700px)" srcSet={portrait} />}
              <PublicationImage {...(useCrops ? { src: art.hero.desktop, unoptimized: true } : imageProps(cover))}
                alt={useCrops ? art.hero.alt : site.photoNotes?.find(note => note.url === cover)?.description ?? site.name}
                fill sizes={coverSizes} loading="eager" fetchPriority="high" />
            </picture>
          </div>
          <figcaption className={styles.caption}>
            <h1 id="home-title">Explore heritage sites</h1>
            {/* One action only. Programmes and site search have their own sections directly below. */}
            <p>HeritageTrail is a guide to {siteCount} heritage sites. Read the story of a place, plan your visit, or join a walk, talk or exhibition.</p>
            <a className={styles.action} href="/sites">Browse all sites</a>
            <a className={styles.credit} href={'/sites/' + site.slug}>
              Photograph: {site.name}, {site.location}
            </a>
          </figcaption>
        </figure>
      ) : (
        <h1 id="home-title"><a href="/sites">Explore heritage sites</a></h1>
      )}
    </section>
  );
}
