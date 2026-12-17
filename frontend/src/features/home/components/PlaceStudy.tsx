'use client';

import { useEffect, useRef, useState } from 'react';
import { useHorizontalSwipe } from '@/components/ui/useHorizontalSwipe';
import { type Site } from '@/lib/api';
import { getImageProps } from 'next/image';
import { imageProps, mediaThumb } from '@/lib/media';
import art from '../home-art.json';
import { usePlayback } from './usePlayback';
import styles from './HomeHero.module.css';

function slideProps(path: string, alt: string) {
  const source = path === art.hero.source
    ? { src: art.hero.desktop, unoptimized: true }
    : imageProps(path);
  return getImageProps({ ...source, alt, fill: true, sizes: '100vw', loading: 'eager', decoding: 'async' }).props;
}

export default function PlaceStudy({ site, featured }: { site: Site; featured: boolean }) {
  const [index, setIndex] = useState(1);
  const [paused, setPaused] = useState(false);
  const [hover, setHover] = useState(false);
  const [loaded, setLoaded] = useState(false);
  const [missing, setMissing] = useState<string[]>([]);
  const frame = useRef<HTMLDivElement>(null);
  const { inView, allowed } = usePlayback(frame);
  const slides = featured ? art.views.filter(item =>
    site.images.includes(item.image) && !missing.includes(item.image)) : [];
  const controls = slides.length > 1;
  const active = controls ? index % slides.length : 0;
  const playing = controls && allowed && !paused;
  const running = playing && inView && !hover && loaded;

  // Let the browser schedule decoding. Cached images may already be ready at hydration.
  useEffect(() => {
    const images = Array.from(frame.current?.querySelectorAll<HTMLImageElement>('picture img') ?? []);
    function checkSlides() {
      if (!images.every(img => img.complete)) return;
      const failed = images.filter(img => !img.naturalWidth).map(img => img.dataset.photo!);
      if (failed.length) {
        setMissing(failed);
        setIndex(0);
      }
      setLoaded(true);
    }
    images.forEach(img => {
      img.addEventListener('load', checkSlides);
      img.addEventListener('error', checkSlides);
    });
    checkSlides();
    return () => images.forEach(img => {
      img.removeEventListener('load', checkSlides);
      img.removeEventListener('error', checkSlides);
    });
  }, []);

  function choose(next: number) {
    setPaused(true);
    setIndex(next);
  }
  const swipe = useHorizontalSwipe(direction => choose((active + direction + slides.length) % slides.length));

  return (
    <figure className={styles.feature} aria-label={controls ? "Architectural views" : undefined} data-running={running} data-automatic={playing}
      onFocus={event => { if (event.target.matches(':focus-visible')) setPaused(true); }}>
      <div className={styles.image} ref={frame} {...(controls ? swipe : {})}>
        <div className={styles.frame}>
          {controls ? slides.map((item, i) => {
            const arches = item.image === art.hero.source;
            return (
              <picture key={item.image} aria-hidden={i !== active}>
                {arches && <source media="(max-width: 700px)" srcSet={art.hero.mobile} />}
                <img {...slideProps(item.image, arches ? art.hero.alt : item.caption)} data-photo={item.image} fetchPriority={i === active ? 'high' : 'low'} />
              </picture>
            );
          }) : <img {...slideProps(site.images.find(src => !missing.includes(src)) || site.images[0], site.name)}
            fetchPriority="high" />}
        </div>
      </div>
      <figcaption className={styles.caption}>
        <div className={`${styles.title} cover-type`}>
          <h1 id="home-title">Explore heritage sites</h1>
          <p>Discover their history and architecture. <a href="/events">Join our walks, talks and exhibitions.</a></p>
          <a className={styles.credit} href={'/sites/' + site.slug}>
            {site.name} · {site.location} <span aria-hidden="true">↗</span>
          </a>
        </div>
        {controls && <div className={styles.choices} role="group" aria-label="Choose an architectural view"
          onPointerEnter={event => { if (event.pointerType === 'mouse') setHover(true); }}
          onPointerLeave={() => setHover(false)}>
          {allowed && <button type="button" className={styles.rotation}
            aria-label={paused ? 'Start slideshow' : 'Pause slideshow'}
            onClick={() => { setPaused(!paused); setHover(false); }}>
            <svg aria-hidden="true" viewBox="0 0 24 24" width="20" height="20" fill="currentColor">
              <path d={paused ? 'M7 4v16l13-8z' : 'M6 4h4v16H6zm8 0h4v16h-4z'} />
            </svg>
          </button>}
          {slides.map((item, i) => (
            <button type="button" key={item.image} aria-label={item.label} title={item.label}
              className={styles.thumb} aria-pressed={active === i} onClick={() => choose(i)}>
              <img src={mediaThumb(item.image)} alt="" decoding="async" />
              {active === i && <span aria-hidden="true" className={styles.timer}
                onAnimationIteration={() => { if (running) setIndex((active + 1) % slides.length); }} />}
            </button>
          ))}
        </div>}
        <span className="sr-only" aria-live={playing ? 'off' : 'polite'}>{slides[active]?.caption}</span>
      </figcaption>
    </figure>
  );
}
