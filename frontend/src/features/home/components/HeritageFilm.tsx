'use client';
// The film chapter of the home page: a short film shot at the Alhambra, started by the visitor.
// It is a client component because it holds play state and pauses the film when it scrolls out of view.
import { useEffect, useRef, useState } from 'react';
import Link from 'next/link';
import { media } from '@/lib/api';
import styles from './HeritageFilm.module.css';
import Icon from '@/components/brand/Icon';
import art from '../home-art.json';

export default function HeritageFilm() {
  const video = useRef<HTMLVideoElement>(null);
  const [playing, setPlaying] = useState(false);
  const [error, setError] = useState(false);

  // Pause the film when it leaves the viewport, so it never keeps playing unseen.
  useEffect(() => {
    const observer = new IntersectionObserver(([entry]) => {
      if (!entry.isIntersecting) video.current?.pause();
    });
    if (video.current) observer.observe(video.current);
    return () => observer.disconnect();
  }, []);

  return (
    <section
      id="heritage-in-motion"
      className={styles.section}
      aria-labelledby="film-title"
    >
      <div className={styles.copy}>
        <h2 id="film-title">
          And then,
          <br />
          <em>the water.</em>
        </h2>
        <Link href={'/sites/' + art.siteSlug}>
          The Alhambra’s history &amp; architecture
        </Link>
      </div>

      <div className={styles.frame}>
        {/* preload="none": nothing is downloaded until the visitor presses play. */}
        <video
          ref={video}
          controls={playing}
          playsInline
          preload="none"
          poster={media(art.film.poster)}
          onPlay={() => setPlaying(true)}
          onPause={() => setPlaying(false)}
          onEnded={() => setPlaying(false)}
          onError={() => setError(true)}
        >
          <source src={media(art.film.source)} type="video/mp4" />
          <track kind="captions" src="/assets/captions/alhambra-fountain.vtt" srcLang="en" label="English captions" />
        </video>

        {/* The custom play button; once playing, the browser's own controls take over. */}
        {!playing && !error && (
          <button
            className={styles.play}
            onClick={() => {
              setError(false);
              video.current?.play().catch(() => setError(true));
            }}
          >
            <Icon name="play" /> Play the film
          </button>
        )}
        {error && (
          <p className={styles.error} role="status">
            The film could not load.{' '}
            <a href={media(art.film.source)}>Open the video</a>
          </p>
        )}
      </div>

      <div className={styles.caption}>
        <span>At the Alhambra’s fountain · Granada, Spain</span>
        <span>Film</span>
      </div>
    </section>
  );
}
