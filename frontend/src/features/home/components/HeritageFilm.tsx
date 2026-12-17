'use client';

import { useEffect, useRef, useState } from 'react';
import Link from 'next/link';
import { media } from '@/lib/api';
import { usePlayback } from './usePlayback';
import styles from './HeritageFilm.module.css';
import art from '../home-art.json';

export default function HeritageFilm() {
  const video = useRef<HTMLVideoElement>(null);
  const attempted = useRef(false);
  const [error, setError] = useState(false);
  const { inView, allowed } = usePlayback(video);

  useEffect(() => {
    const film = video.current;
    if (!film) return;
    if (!inView || !allowed) {
      film.pause();
      return;
    }
    // One silent start per visit. A manual pause, a rejected request or the
    // end of the film leaves playback entirely with the native controls.
    if (!attempted.current && film.paused && !film.ended) {
      attempted.current = true;
      film.muted = true;
      void film.play().catch(() => { /* Native play remains available. */ });
    }
  }, [inView, allowed]);

  return (
    <section id="heritage-in-motion" className={styles.section} aria-labelledby="film-title">
      <div className={styles.frame}>
        <video ref={video} muted controls playsInline preload="none" poster={media(art.film.poster)}
          aria-labelledby="film-title" onPlay={() => { attempted.current = true; }} onError={() => setError(true)}>
          <source src={media(art.film.source)} type="video/mp4" />
          <track kind="captions" src="/assets/captions/alhambra-fountain.vtt" srcLang="en" label="English captions" />
        </video>
        {error && <p className={styles.error} role="status">
          The film could not load. <a href={media(art.film.source)}>Open the video</a>
        </p>}
      </div>
      <h2 id="film-title"><Link href={'/sites/' + art.siteSlug}>The Alhambra fountain ↗</Link></h2>
    </section>
  );
}
