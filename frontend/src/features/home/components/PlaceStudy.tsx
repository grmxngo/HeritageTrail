'use client';

import { useEffect, useRef, useState } from 'react';
import { useHorizontalSwipe } from '@/components/ui/useHorizontalSwipe';
import { media, mediaThumb, type Site } from '@/lib/api';
import art from '../home-art.json';
import { usePlayback } from './usePlayback';
import styles from './HomeHero.module.css';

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

  // A cached photo can settle before hydration. Skip failed photos and
  // never start a transition onto an empty frame.
  useEffect(() => {
    const images = Array.from(frame.current?.querySelectorAll<HTMLImageElement>('picture img') ?? []);
    if (!images.length) return;
    let cancelled = false;
    Promise.all(images.map(async img => {
      try {
        await img.decode();
      } catch {
        if (!img.naturalWidth) return img.dataset.photo;
      }
    })).then(results => {
      if (cancelled) return;
      const errors = results.filter((src): src is string => !!src);
      if (errors.length) {
        setMissing(errors);
        setIndex(0);
      }
      setLoaded(true);
    });
    return () => { cancelled = true; };
  }, []);

  function choose(next: number) {
    setPaused(true);
    setIndex(next);
  }
  const swipe = useHorizontalSwipe(direction => choose((active + direction + slides.length) % slides.length));

  return (
    <figure className={styles.feature} aria-label={controls ? "Architectural views" : undefined} data-running={running} data-automatic={playing}
      onPointerEnter={event => { if (event.pointerType === 'mouse') setHover(true); }}
      onPointerLeave={() => setHover(false)}
      onFocus={event => { if (event.target.matches(':focus-visible')) setPaused(true); }}>
      <div className={styles.image} ref={frame} {...(controls ? swipe : {})}>
        <div className={styles.camera}>
          <div className={styles.frame}>
            {controls ? slides.map((item, i) => {
              const arches = item.image === art.hero.source;
              return (
                <picture key={item.image} aria-hidden={i !== active}>
                  {arches && <source media="(max-width: 700px)" srcSet={art.hero.mobile} />}
                  <img data-photo={item.image} src={arches ? art.hero.desktop : media(item.image)}
                    alt={arches ? art.hero.alt : item.caption} fetchPriority={arches ? 'high' : 'low'} />
                </picture>
              );
            }) : <img src={media(site.images.find(src => !missing.includes(src)) || site.images[0])}
              alt={site.name} fetchPriority="high" />}
          </div>
        </div>
        {controls && allowed && (
          <button type="button" className={styles.rotation}
            aria-label={paused ? 'Start slideshow' : 'Pause slideshow'}
            onClick={() => { setPaused(!paused); setHover(false); }}>
            <svg aria-hidden="true" viewBox="0 0 24 24" width="20" height="20" fill="currentColor">
              <path d={paused ? 'M7 4v16l13-8z' : 'M6 4h4v16H6zm8 0h4v16h-4z'} />
            </svg>
          </button>
        )}
      </div>
      <figcaption className={styles.caption}>
        <div>
          <p>{site.location}</p>
          <h1 id="home-title">
            <a href={'/sites/' + site.slug}>{site.name} <span aria-hidden="true">↗</span></a>
          </h1>
        </div>
        {controls && <div className={styles.choices} role="group" aria-label="Choose an architectural view">
          {slides.map((item, i) => (
            <button type="button" key={item.image} aria-label={item.label} title={item.label}
              aria-pressed={active === i} onClick={() => choose(i)}>
              <img src={mediaThumb(item.image)} alt="" />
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
