'use client';

import { type CSSProperties, type ReactNode, useCallback, useEffect, useRef, useState } from 'react';
import { getImageProps } from 'next/image';
import { motionTiming } from '@/lib/motion';
import PublicationImage from '@/components/ui/PublicationImage';
import { coverSizes, imageProps } from '@/lib/media';
import { followReader } from './reading';

// One photograph of a stage. "held" shows it without colour: a programme that is over.
export type StagePhoto = { src: string; alt: string; focus?: string; held?: boolean };

type Props = {
  /** Every photograph the text can ask for, by its key. Use the same key on every page for the same photograph. */
  photos: Record<string, StagePhoto>;
  /** The key of the photograph shown first. */
  first?: string;
  /** Words on the photograph. Leave it out and set "open" to start with the text beside it. */
  cover?: ReactNode;
  open?: boolean;
  /** The photograph fills the first screen. Otherwise the first line of the text shows under it. */
  full?: boolean;
  /** A form page: the photograph is not pinned on a phone, where the keyboard needs the room. */
  form?: boolean;
  /** Each chapter opens on a photograph across the page. Its text then covers the right half. */
  chapters?: boolean;
  children: ReactNode;
};

// The photograph stays, the text passes it. A step in the text (data-step data-photo="key") brings its own photograph.
// All text is in the page from the start, so nothing is lost without JavaScript.
export default function Stage({ photos, first = Object.keys(photos)[0], cover, open = false, full = false, form = false, chapters = false, children }: Props) {
  const root = useRef<HTMLDivElement>(null);
  const frame = useRef<HTMLDivElement>(null);
  const kept = useRef<HTMLDivElement>(null);
  // The photographs in the frame, in the order they came. Those above the current one fade out again.
  const start = first && photos[first] ? [first] : [];
  const [{ layers, current }, setStack] = useState({ layers: start, current: first });
  // Loaded and decoded, so ready to appear.
  const [drawn, setDrawn] = useState(start);
  const known = useRef(photos);
  known.current = photos;

  const started = useRef(false);

  const show = useCallback((key: string) => {
    started.current = true;
    // The reader has already moved on from the photograph the page opened with.
    if (kept.current?.dataset.key && kept.current.dataset.key !== key) window.setTimeout(() => kept.current?.removeAttribute('style'), 500);
    if (known.current[key]) setStack(now => ({ layers: now.layers.includes(key) ? now.layers : [...now.layers.slice(-5), key], current: key }));
  }, []);
  // The next photographs load before the reader reaches them.
  const ahead = useRef(new Map<string, HTMLImageElement>());
  const prepare = useCallback((keys: string[]) => {
    for (const key of keys) {
      const photo = known.current[key];
      if (!photo || ahead.current.has(key)) continue;
      const image = new Image(), { sizes, srcSet, src } = getImageProps({ ...imageProps(photo.src), alt: '', fill: true, sizes: coverSizes }).props;
      if (srcSet) Object.assign(image, { sizes, srcset: srcSet });
      image.src = src;
      image.decode().catch(() => { /* the frame loads it again when it is wanted */ });
      ahead.current.set(key, image);
    }
  }, []);
  useEffect(() => followReader(root.current!, show, prepare), [show, prepare]);
  useEffect(() => { frame.current!.dataset.live = 'true'; }, []);

  // A first photograph that comes late fades in like the others instead of appearing at once.
  useEffect(() => {
    const image = frame.current!.querySelector<HTMLImageElement>('.photographs-stack img');
    if (image && !image.complete) setDrawn([]);
  }, []);
  const ready = useCallback((key: string) => setDrawn(now => now.includes(key) ? now : [...now, key]), []);
  // Once the wanted photograph has faded in, the others can go.
  const up = !!current && drawn.includes(current);
  // Keep the visible backdrop while decoding. A layer already fading out must
  // not reappear just because a newer photograph is loading above it.
  const [visible, setVisible] = useState(start);
  useEffect(() => {
    if (!up) return;
    setVisible(previous => layers.filter((key, index) =>
      key === current || (index < layers.indexOf(current) && previous.includes(key))));
  }, [current, layers, up]);
  useEffect(() => {
    if (!up) return;
    // The same photograph stays on top until this one has faded in below it.
    if (started.current && kept.current?.dataset.key !== current) kept.current?.removeAttribute('style');
    const timer = window.setTimeout(() => {
      kept.current?.removeAttribute('style');
      setStack(now => now.layers.length > 1 ? { layers: [current], current } : now);
      setDrawn(now => now.length > 1 ? [current] : now);
    }, motionTiming(root.current!, '--motion-photo').duration + 50);
    return () => window.clearTimeout(timer);
  }, [current, up]);

  return (
    <div className="stage" ref={root} data-open={open ? '' : undefined} data-full={full ? '' : undefined} data-form={form ? '' : undefined} data-chapters={chapters ? '' : undefined} data-first={first}
      data-plain={first && photos[first] ? undefined : ''}>
      <div className="frame" ref={frame}>
        <div className="photographs-stack">
          {layers.map(key => photos[key] && (
            <Photograph key={key} name={key} photo={photos[key]} first={key === first} ready={ready}
              on={drawn.includes(key) && visible.includes(key)} waiting={!drawn.includes(key)} />
          ))}
          {/* Filled by page-transitions.ts while the page opens. */}
          <div className="photograph-kept" ref={kept} aria-hidden="true" suppressHydrationWarning />
        </div>
        {cover && <div className="cover">{cover}</div>}
      </div>
      <div className="panel">{children}</div>
    </div>
  );
}

// The part of the photograph that matters stays visible when the text covers the right half.
const shift = (focus = '50%') => Math.max(0, Math.min(50, parseFloat(focus) - 25)) + '%';

// The same for a photograph enlarged by a quarter, which can move a tenth of its width without baring an edge.
const aside = (focus = '50%') => Math.max(-11, Math.min(11, 37.5 - 1.25 * parseFloat(focus))) + '%';

function Photograph({ name, photo, first, on, waiting, ready }: {
  name: string; photo: StagePhoto; first: boolean; on: boolean; waiting: boolean; ready: (key: string) => void;
}) {
  const image = useRef<HTMLImageElement>(null);
  const style = { objectPosition: photo.focus, '--shift': shift(photo.focus), '--aside': aside(photo.focus) } as CSSProperties;

  const loaded = useCallback(() => {
    const element = image.current;
    if (!element?.naturalWidth) return;
    // Loaded is not yet drawable. Without this wait a slow computer fades to an empty frame.
    // The two frames let the browser draw it transparent first, or it would appear at once.
    element.decode().catch(() => { /* shown as soon as the browser can */ })
      .then(() => requestAnimationFrame(() => requestAnimationFrame(() => ready(name))));
    const remember = (window as { rememberPhotograph?: (key: string, src: string, css: string) => void }).rememberPhotograph;
    remember?.(name, element.currentSrc, `background-position:${photo.focus ?? '50% 50%'};--shift:${shift(photo.focus)}`);
  }, [name, photo.focus, ready]);
  // A cached photograph may be complete before React listens.
  useEffect(() => { if (image.current?.complete) loaded(); }, [loaded]);

  return <PublicationImage {...imageProps(photo.src)} ref={image} fill alt={photo.alt} sizes={coverSizes} style={style}
    data-key={name} data-on={on ? '' : undefined} data-waiting={waiting ? '' : undefined} data-held={photo.held ? '' : undefined}
    priority={first} fetchPriority={first ? 'high' : undefined} loading={first ? undefined : 'eager'} onLoad={loaded} />;
}
