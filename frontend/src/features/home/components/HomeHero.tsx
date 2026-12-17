import type { Site } from '@/lib/api/contracts';
import PlaceStudy from './PlaceStudy';
import art from '../home-art.json';
import styles from './HomeHero.module.css';

export default function HomeHero({ site }: { site?: Site }) {
  const featured = site?.slug === art.siteSlug && site.images.includes(art.hero.source);
  return (
    <section className={styles.hero} aria-labelledby="home-title">
      {site?.images.length ? (
        <PlaceStudy key={site.slug} site={site} featured={!!featured} />
      ) : (
        <h1 id="home-title"><a href="/sites">Explore heritage sites →</a></h1>
      )}
    </section>
  );
}
