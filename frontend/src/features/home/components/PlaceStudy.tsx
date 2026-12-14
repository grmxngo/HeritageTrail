'use client';

// The two views connect the site's setting with its architectural detail.
import { useState } from 'react';
import Image from 'next/image';
import Link from 'next/link';
import { media } from '@/lib/api';
import art from '../home-art.json';
import styles from './PlaceStudy.module.css';

export default function PlaceStudy() {
  const views = art.views;
  // Index of the selected view in the list.
  const [selected, setSelected] = useState(0);
  const view = views[selected];
  return (
    <section
      id="look-closer"
      className={styles.study}
      aria-labelledby="study-title"
    >
      <div className={styles.copy}>
        <p className="eyebrow">Look closer · Alhambra</p>
        <h2 id="study-title">
          From landscape
          <br />
          <em>to carved stone.</em>
        </h2>
        <p className={styles.detail} aria-live="polite">
          {view.detail}
        </p>
        {/* aria-pressed marks the chosen view; aria-live announces the new detail line below. */}
        <div
          role="group"
          className={styles.choices}
          aria-label="Choose an architectural view"
        >
          {views.map((item, index) => (
            <button
              key={item.label}
              type="button"
              aria-pressed={selected === index}
              onClick={() => setSelected(index)}
            >
              {item.label}
            </button>
          ))}
        </div>
        <Link className="text-link" href={'/sites/' + art.siteSlug}>
          Explore the Alhambra
        </Link>
      </div>
      <figure className={styles.frame}>
        <div className={styles.image}>
          <Image
            key={view.image}
            src={media(view.image)}
            alt={view.caption}
            fill
            sizes="(max-width: 800px) 100vw, 65vw"
            unoptimized={/^https?:/.test(view.image)}
          />
        </div>
        <figcaption>
          <span>{view.caption}</span>
        </figcaption>
      </figure>
    </section>
  );
}
