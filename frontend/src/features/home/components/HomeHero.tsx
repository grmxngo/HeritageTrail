import type { Site } from '@/lib/api/contracts';
import PlaceStudy from './PlaceStudy';
import art from '../home-art.json';
import styles from './HomeHero.module.css';

export default function HomeHero({ site }: { site?: Site }) {
  const featured = site?.slug === art.siteSlug && art.views.every(view => site.images.includes(view.image));
  return (
    <section className={styles.hero} aria-labelledby="home-title">
      {site?.images.length ? (
        <PlaceStudy site={site} featured={!!featured} />
      ) : (
        <h1 id="home-title"><a href="/sites">Heritage Sites →</a></h1>
      )}
    </section>
  );
}
