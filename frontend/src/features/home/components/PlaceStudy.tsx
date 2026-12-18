'use client';

import { useEffect, useRef, useState } from 'react';
import { useHorizontalSwipe } from '@/components/ui/useHorizontalSwipe';
import { type Site } from '@/lib/api';
import Image, { getImageProps } from 'next/image';
import { coverSizes, imageProps, thumbnailProps } from '@/lib/media';
import art from '../home-art.json';
import PlaybackToggle from './PlaybackToggle';
import { usePlayback } from './usePlayback';
import styles from './HomeHero.module.css';

function slideProps(path: string, alt: string, priority = false) {
  const source = path === art.hero.source
    ? { src: art.hero.desktop, unoptimized: true }
    : imageProps(path);
  return getImageProps({ ...source, alt, fill: true, sizes: coverSizes, loading: priority ? 'eager' : 'lazy', decoding: 'async' }).props;
}

export default function PlaceStudy({ site, featured }: { site: Site; featured: boolean }) {
  const [requested, setRequested] = useState([art.hero.source]);
  const [visible, setVisible] = useState('');
  const [missing, setMissing] = useState<string[]>([]);
  const frame = useRef<HTMLDivElement>(null);
  const { allowed, automatic, running: visiblePlayback, paused, setPaused, hover, hoverEvents } = usePlayback(frame);
  const slides = featured ? art.views.filter(item =>
    site.images.includes(item.image) && !missing.includes(item.image)) : [];
  const controls = slides.length > 1;
  const target = slides.find(item => item.image === requested.at(-1)) ?? slides[0];
  const active = Math.max(0, slides.findIndex(item => item.image === (visible || art.hero.source)));
  const playing = controls && automatic;
  const running = controls && visiblePlayback && visible === target?.image;

  // Hidden slides share the same viewport. Mount their sources only on demand,
  // and leave the previous picture visible until its replacement has loaded.
  useEffect(() => {
    const image = frame.current?.querySelector<HTMLImageElement>('picture[data-requested=true] img');
    const path = target?.image;
    if (!image || !path) return;
    const loaded = () => setVisible(path);
    const failed = () => setMissing(paths => [...paths, path]);
    if (image.complete) {
      if (image.naturalWidth) loaded();
      else failed();
      return;
    }
    image.addEventListener('load', loaded);
    image.addEventListener('error', failed);
    return () => {
      image.removeEventListener('load', loaded);
      image.removeEventListener('error', failed);
    };
  }, [target?.image]);

  const next = controls ? slides[(active + 1) % slides.length].image : undefined;
  useEffect(() => {
    if (!running || !next) return;
    const timer = window.setTimeout(() => request(next), 6000);
    return () => window.clearTimeout(timer);
  }, [next, running]);

  function request(path: string) {
    setRequested(paths => [...paths.filter(item => item !== path), path]);
  }

  function choose(index: number) {
    if (!hover) setPaused(true);
    request(slides[index].image);
  }
  const swipe = useHorizontalSwipe(direction => choose((active + direction + slides.length) % slides.length));

  return (
    <figure className={styles.feature} aria-label={controls ? "Architectural views" : undefined} data-running={running} data-automatic={playing}
      {...hoverEvents}
      onFocus={event => { if (event.target.matches(':focus-visible')) setPaused(true); }}>
      <div className={styles.image} ref={frame} {...(controls ? swipe : {})}>
        <div className={styles.frame}>
          {controls ? slides.map((item, i) => {
            const arches = item.image === art.hero.source;
            return (
              <picture key={item.image} aria-hidden={i !== active} data-requested={item === target}>
                {arches && <source media="(max-width: 700px)" srcSet={art.hero.mobile} />}
                {(item === target || requested.includes(item.image)) &&
                  <img {...slideProps(item.image, arches ? art.hero.alt : item.caption, arches)}
                    fetchPriority={arches ? 'high' : 'auto'} />}
              </picture>
            );
          }) : <img {...slideProps(site.images.find(src => !missing.includes(src)) || site.images[0], site.name, true)}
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
        {controls && <div className={styles.choices} role="group" aria-label="Choose an architectural view">
          {allowed && <PlaybackToggle className={styles.rotation} paused={paused}
            label={paused ? 'Start slideshow' : 'Pause slideshow'} onToggle={() => setPaused(!paused)} />}
          {slides.map((item, i) => (
            <button type="button" key={item.image} aria-label={item.label} title={item.label}
              className={styles.thumb} aria-pressed={active === i} onClick={() => choose(i)}>
              <Image {...thumbnailProps(item.image)} alt="" width={80} height={60} fetchPriority="low" />
            </button>
          ))}
        </div>}
        <span className="sr-only" aria-live={playing ? 'off' : 'polite'}>{slides[active]?.caption}</span>
      </figcaption>
    </figure>
  );
}
