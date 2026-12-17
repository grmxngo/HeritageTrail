'use client';

import { useEffect, useRef, useState } from 'react';
import { mediaThumb } from '@/lib/media';
import { usePlayback } from './usePlayback';
import styles from './PlaceRail.module.css';

type Place = { slug: string; name: string; location: string; image: string };

// Native horizontal scrolling keeps touch, keyboard focus and vertical wheel input independent.
export default function PlaceRail({ places }: { places: Place[] }) {
  const track = useRef<HTMLDivElement>(null);
  const { allowed, inView } = usePlayback(track);
  const [paused, setPaused] = useState(false);
  const [hover, setHover] = useState(false);
  const [overflow, setOverflow] = useState(places.length > 3);

  useEffect(() => {
    const row = track.current!;
    if (!('ResizeObserver' in window)) return;
    const observer = new ResizeObserver(() => setOverflow(row.scrollWidth > row.clientWidth + 1));
    observer.observe(row);
    return () => observer.disconnect();
  }, [places.length]);

  function advance(direction: number, automatic = false) {
    const row = track.current;
    if (!row || row.children.length < 2) return;
    const end = row.scrollWidth - row.clientWidth;
    const step = (row.children[1] as HTMLElement).offsetLeft - (row.children[0] as HTMLElement).offsetLeft;
    const last = direction > 0 && row.scrollLeft >= end - 1;
    const first = direction < 0 && row.scrollLeft <= 1;
    if (!automatic || last) setPaused(true);
    if (automatic && last) return;
    // A manual wrap jumps directly, avoiding a fast sweep across the entire collection.
    row.scrollTo({ left: last ? 0 : first ? end : row.scrollLeft + direction * step,
      behavior: first || last ? 'instant' : 'auto' });
  }

  const running = overflow && allowed && inView && !paused && !hover;
  useEffect(() => {
    if (!running) return;
    const timer = window.setInterval(() => advance(1, true), 4800);
    return () => window.clearInterval(timer);
  }, [running]);

  return (
    <section className={styles.rail} aria-labelledby="collection-heading">
      <div className={styles.heading}>
        <h2 id="collection-heading">More to explore</h2>
        {overflow && <div className={styles.controls}>
          {allowed && <button type="button" aria-label={paused ? 'Play collection' : 'Pause collection'}
            onClick={() => {
              const row = track.current!;
              if (paused && row.scrollLeft >= row.scrollWidth - row.clientWidth - 1)
                row.scrollTo({ left: 0, behavior: 'instant' });
              setPaused(!paused);
            }}>
            <svg width="18" height="18" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
              <path d={paused ? 'M7 4v16l13-8z' : 'M6 4h4v16H6zm8 0h4v16h-4z'} />
            </svg>
          </button>}
          <button type="button" aria-label="Previous place" onClick={() => advance(-1)}>←</button>
          <button type="button" aria-label="Next place" onClick={() => advance(1)}>→</button>
        </div>}
      </div>
      <div className={styles.track} ref={track}
        onPointerEnter={e => { if (e.pointerType === 'mouse') setHover(true); }}
        onPointerLeave={() => setHover(false)}
        onPointerDown={event => { if (event.pointerType !== 'mouse') setPaused(true); }}
        onFocus={() => setPaused(true)}
        onWheel={e => { if (e.deltaX || e.shiftKey) setPaused(true); }}>
        {places.map(place => (
          <a className={styles.card} key={place.slug} href={'/sites/' + place.slug}>
            <div><img src={mediaThumb(place.image)} alt="" width="640" height="480" loading="lazy" decoding="async" /></div>
            <p>{place.location}</p>
            <h3>{place.name} <span aria-hidden="true">↗</span></h3>
          </a>
        ))}
      </div>
    </section>
  );
}
