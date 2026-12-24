'use client';

import { useEffect, useRef, useState } from 'react';
import type { GalleryItem } from '@/lib/api/contracts';
import { prepare } from '@/components/ui/PhotoViewer';
import { mediaThumb } from '@/lib/media';
import styles from './GalleryColumns.module.css';

const COLUMNS = 4;
const PER_COLUMN = 5;
const SECONDS_PER_PHOTO = 8;

/**
 * Columns of photographs that run like the two sides of a pulley: neighbours move in opposite directions,
 * and pulling one with the mouse moves the others the other way. They stand still under the pointer, with the
 * keyboard inside, out of view, behind an open photograph, with the pause button and with reduced motion. The complete grid is below.
 */
export default function GalleryColumns({ photos, onOpen, still }:
  { photos: GalleryItem[]; onOpen: (id: string, from: HTMLElement) => void; still: boolean }) {
  const frame = useRef<HTMLDivElement>(null);
  const runs = useRef<Animation[]>([]);
  const drag = useRef<{ y: number; column: number; moved: boolean } | null>(null);
  const [paused, setPaused] = useState(false);
  const [held, setHeld] = useState(false);
  const [visible, setVisible] = useState(false);
  const [running, setRunning] = useState(false);

  // Each column holds its photographs twice and moves by exactly one set, so the loop has no visible seam.
  useEffect(() => {
    const box = frame.current;
    if (!box?.animate || matchMedia('(prefers-reduced-motion: reduce)').matches) return;
    const tracks = [...box.querySelectorAll<HTMLElement>('[data-track]')];
    runs.current = tracks.map((track, at) => {
      const run = track.animate([{ transform: 'translateY(0)' }, { transform: 'translateY(-50%)' }], {
        duration: PER_COLUMN * SECONDS_PER_PHOTO * 1000, iterations: Infinity, direction: at % 2 ? 'reverse' : 'normal',
      });
      run.pause();
      return run;
    });
    setRunning(true);
    const watcher = new IntersectionObserver(([entry]) => setVisible(entry.isIntersecting));
    watcher.observe(box);
    return () => { watcher.disconnect(); runs.current.forEach(run => run.cancel()); runs.current = []; };
  }, []);

  useEffect(() => {
    runs.current.forEach(run => (visible && !paused && !held && !still ? run.play() : run.pause()));
  }, [visible, paused, held, still]);

  // One clock moves every column, as one rope would.
  function pull(event: React.PointerEvent) {
    const from = drag.current;
    if (!from || !runs.current.length) return;
    const distance = event.clientY - from.y;
    if (Math.abs(distance) < 4 && !from.moved) return;
    from.moved = true;
    from.y = event.clientY;
    const track = frame.current!.querySelector<HTMLElement>('[data-track]')!;
    const length = PER_COLUMN * SECONDS_PER_PHOTO * 1000;
    const change = distance / (track.offsetHeight / 2) * length * (from.column % 2 ? 1 : -1);
    const time = ((Number(runs.current[0].currentTime) + change) % length + length) % length;
    runs.current.forEach(run => { run.currentTime = time; });
  }

  // Start from the end of the collection, because the grid below starts with the first photographs.
  const order = [...photos].reverse();
  // Every column needs the same number of photographs, or the columns would drift apart.
  const columns = Array.from({ length: COLUMNS }, (_, column) =>
    order.filter((_, at) => at % COLUMNS === column).slice(0, PER_COLUMN));
  if (columns.some(column => column.length < PER_COLUMN)) return null;

  return (
    <section className={styles.band} aria-label="Moving photographs">
      <div ref={frame} className={styles.columns}
        onPointerEnter={event => { if (event.pointerType === 'mouse') setHeld(true); }}
        onPointerLeave={() => { setHeld(false); drag.current = null; }}
        onFocus={event => { if (event.target.matches(':focus-visible')) setHeld(true); }}
        onBlur={() => setHeld(false)}
        onPointerMove={pull} onPointerUp={() => { setTimeout(() => { drag.current = null; }); }}>
        {columns.map((column, at) => (
          <div key={at} className={styles.column}
            onPointerDown={event => { if (event.pointerType === 'mouse' && event.button === 0) drag.current = { y: event.clientY, column: at, moved: false }; }}>
            <div data-track className={styles.track}>
              {[...column, ...column].map((photo, n) => {
                const copy = n >= PER_COLUMN;
                return (
                  <button key={n} type="button" className={styles.photo} tabIndex={copy ? -1 : undefined} aria-hidden={copy || undefined}
                    aria-label={copy ? undefined : 'Enlarge: ' + photo.caption}
                    onPointerEnter={() => prepare(photo.imageUrl)}
                    onClick={event => { if (!drag.current?.moved) onOpen(photo.id, event.currentTarget); }}>
                    <img src={mediaThumb(photo.imageUrl)} alt="" width={480} height={360} draggable={false} />
                  </button>
                );
              })}
            </div>
          </div>
        ))}
      </div>
      {running && <button type="button" className={styles.pause} onClick={() => setPaused(!paused)}
        aria-label={paused ? 'Play the photographs' : 'Pause the photographs'}>
        <svg width="14" height="14" viewBox="0 0 14 14" fill="currentColor" aria-hidden="true">
          {paused ? <path d="M3 1l10 6-10 6z" /> : <path d="M2 1h3.5v12H2zM8.5 1H12v12H8.5z" />}
        </svg>
      </button>}
    </section>
  );
}
