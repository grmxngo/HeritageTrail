'use client';

import { type CSSProperties, type ReactNode, useCallback, useEffect, useRef, useState } from 'react';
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
  /** A form page: the photograph is not pinned on a phone, where the keyboard needs the room. */
  form?: boolean;
  /** Each chapter opens on a photograph across the page. Its text then covers the right half. */
  chapters?: boolean;
  children: ReactNode;
};

// The photograph stays, the text passes it. A step in the text (data-step data-photo="key") brings its own photograph.
// All text is in the page from the start, so nothing is lost without JavaScript.
export default function Stage({ photos, first = Object.keys(photos)[0], cover, open = false, form = false, chapters = false, children }: Props) {
  const root = useRef<HTMLDivElement>(null);
  const frame = useRef<HTMLDivElement>(null);
  const kept = useRef<HTMLDivElement>(null);
  const [layers, setLayers] = useState(first && photos[first] ? [first] : []);
  const known = useRef(photos);
  known.current = photos;

  const started = useRef(false);

  const show = useCallback((key: string) => {
    started.current = true;
    // The reader has already moved on from the photograph the page opened with.
    if (kept.current?.dataset.key && kept.current.dataset.key !== key) window.setTimeout(() => kept.current?.removeAttribute('style'), 500);
    if (known.current[key]) setLayers(now => now.at(-1) === key ? now : [...now.filter(item => item !== key).slice(-2), key]);
  }, []);
  useEffect(() => followReader(root.current!, show), [show]);
  useEffect(() => { frame.current!.dataset.live = 'true'; }, []);

  // Once the wanted photograph is up, the ones below it can go.
  const settled = useCallback((key: string) => {
    if (started.current || kept.current?.dataset.key === key) kept.current?.removeAttribute('style');
    window.setTimeout(() => setLayers(now => now.at(-1) === key ? [key] : now), 600);
  }, []);

  return (
    <div className="stage" ref={root} data-open={open ? '' : undefined} data-form={form ? '' : undefined} data-chapters={chapters ? '' : undefined} data-first={first}
      data-plain={first && photos[first] ? undefined : ''}>
      <div className="frame" ref={frame}>
        <div className="photographs-stack">
          {layers.map((key, at) => photos[key] && (
            <Photograph key={key} name={key} photo={photos[key]} first={key === first} top={at === layers.length - 1} settled={settled} />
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

function Photograph({ name, photo, first, top, settled }: {
  name: string; photo: StagePhoto; first: boolean; top: boolean; settled: (key: string) => void;
}) {
  const image = useRef<HTMLImageElement>(null);
  const [on, setOn] = useState(first);
  const style = { objectPosition: photo.focus, '--shift': shift(photo.focus), '--aside': aside(photo.focus) } as CSSProperties;

  const ready = useCallback(() => {
    const element = image.current;
    if (!element?.naturalWidth) return;
    // Loaded is not yet drawable. Without this wait a slow computer fades to an empty frame.
    element.decode().catch(() => { /* shown as soon as the browser can */ }).then(() => setOn(true));
    const remember = (window as { rememberPhotograph?: (key: string, src: string, css: string) => void }).rememberPhotograph;
    remember?.(name, element.currentSrc, `background-position:${photo.focus ?? '50% 50%'};--shift:${shift(photo.focus)}`);
  }, [name, photo.focus]);
  // A cached photograph may be complete before React listens.
  useEffect(() => { if (image.current?.complete) ready(); }, [ready]);
  useEffect(() => { if (on && top) settled(name); }, [on, top, name, settled]);

  return <PublicationImage {...imageProps(photo.src)} ref={image} fill alt={photo.alt} sizes={coverSizes} style={style}
    data-key={name} data-on={on ? '' : undefined} data-held={photo.held ? '' : undefined}
    priority={first} fetchPriority={first ? 'high' : undefined} loading={first ? undefined : 'eager'} onLoad={ready} />;
}
