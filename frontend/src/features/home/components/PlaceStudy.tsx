'use client';
import { useState } from 'react';
import Link from 'next/link';
import Image from 'next/image';
import { media, type Site } from '@/lib/api';
import art from '../home-art.json';
import styles from './HomeHero.module.css';

export default function PlaceStudy({ site, featured }: { site: Site; featured: boolean }) {
  const [detail, setDetail] = useState(true);
  const view = featured ? art.views[detail ? 1 : 0] : undefined;
  const src = view?.image || site.images[0];
  return (
    <figure className={styles.feature} data-hero-enter>
      <Link href={'/sites/' + site.slug} className={styles.image} aria-label={'Discover ' + site.name}>
        {featured && detail ? (
          <picture>
            <source media="(max-width: 700px)" srcSet={art.hero.mobile} />
            <img src={art.hero.desktop} alt={art.hero.alt} width="1600" height="1063" fetchPriority="high" />
          </picture>
        ) : (
          <Image src={media(src)} alt={view?.caption || site.name} fill sizes="(max-width: 700px) 100vw, 56vw" priority unoptimized={/^https?:/.test(src)} />
        )}
      </Link>
      <figcaption>
        <span aria-live="polite">{view?.caption || site.location}</span>
        {featured && <div role="group" aria-label="Choose an architectural view">
          {art.views.map((item, index) => <button key={item.label} type="button"
            aria-pressed={detail === (index === 1)} onClick={() => setDetail(index === 1)}>
            {item.label}
          </button>)}
        </div>}
      </figcaption>
    </figure>
  );
}
