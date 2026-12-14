'use client';

import { useHorizontalSwipe } from '@/components/ui/useHorizontalSwipe';
import { useState } from 'react';
import { media, mediaThumb, type Site } from '@/lib/api';
import art from '../home-art.json';
import styles from './HomeHero.module.css';

export default function PlaceStudy({ site, featured }: { site: Site; featured: boolean }) {
  const [detail, setDetail] = useState(true);
  const [failed, setFailed] = useState(false);
  const swipe = useHorizontalSwipe(direction => setDetail(direction > 0));
  const controls = featured && !failed;
  const view = controls ? art.views[detail ? 1 : 0] : undefined;

  return (
    <figure className={styles.feature} data-detail={detail}>
      <div className={styles.image} {...(controls ? swipe : {})}>
        <div className={styles.camera}>
          <div className={styles.frame}>
            <img src={media(featured ? art.views[0].image : site.images[0])}
              alt={featured ? art.views[0].caption : site.name} aria-hidden={controls && detail}
              fetchPriority={featured ? 'low' : 'high'} />
            {controls && <picture aria-hidden={!detail}>
              <source media="(max-width: 700px)" srcSet={art.hero.mobile} />
              <img src={art.hero.desktop} alt={art.hero.alt} width={1600} height={1063}
                fetchPriority="high" onError={() => setFailed(true)} />
            </picture>}
          </div>
        </div>
      </div>
      <figcaption className={styles.caption}>
        <div>
          <p>{site.location}</p>
          <h1 id="home-title">
            <a href={'/sites/' + site.slug}>{site.name} <span aria-hidden="true">↗</span></a>
          </h1>
        </div>
        {controls && <div className={styles.choices} role="group" aria-label="Choose an architectural view">
          {art.views.map((item, i) => (
            <button type="button" key={item.image} aria-label={item.label} title={item.label}
              aria-pressed={detail === (i === 1)} onClick={() => setDetail(i === 1)}>
              <img src={mediaThumb(item.image)} alt="" />
            </button>
          ))}
        </div>}
        <span className="sr-only" aria-live="polite">{view?.caption}</span>
      </figcaption>
    </figure>
  );
}
