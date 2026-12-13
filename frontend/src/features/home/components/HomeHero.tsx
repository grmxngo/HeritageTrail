import Link from 'next/link';
import Image from 'next/image';
import art from '../home-art.json';
import { media } from '@/lib/api';
import type { Site } from '@/lib/api/contracts';
import styles from './HomeHero.module.css';

export default function HomeHero({ site }: { site?: Site }) {
  const isFeatured = site?.slug === art.siteSlug && site.images.includes(art.hero.source);
  const photograph = site?.images[0];

  return (
    <section className={styles.hero} aria-labelledby="home-title">
      <div className={styles.content} data-hero-enter>
        <p className="eyebrow">History, architecture &amp; culture</p>
        <h1 id="home-title">Places hold<br /><em>our stories.</em></h1>
        <p className={styles.introduction}>
          Discover the places, people and traditions that shape our shared heritage.
        </p>
        <div className={styles.actions}>
          <a className="btn" href="#discover">Explore heritage sites</a>
          <a className="text-link" href="#programmes">Find a programme</a>
        </div>
        <p className={styles.note}>Look closely. There is a history in every detail.</p>
      </div>
      {site && photograph && (
        <figure className={styles.feature} data-hero-enter>
          <Link href={'/sites/' + site.slug} className={styles.image} aria-label={'Discover ' + site.name}>
            {isFeatured ? (
              <picture>
                <source media="(max-width: 700px)" srcSet={art.hero.mobile} />
                <img src={art.hero.desktop} alt={art.hero.alt} width="1600" height="1063" fetchPriority="high" />
              </picture>
            ) : (
              <Image src={media(photograph)} alt={site.name} fill sizes="(max-width: 700px) 100vw, 55vw" priority unoptimized={/^https?:/.test(photograph)} />
            )}
          </Link>
          <figcaption>
            <span><span className={styles.label}>In focus</span><Link href={'/sites/' + site.slug}>{site.name}</Link></span>
            <span>{site.location}</span>
          </figcaption>
        </figure>
      )}
    </section>
  );
}
