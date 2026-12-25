'use client';
// One photograph at full size, for the gallery and for the photographs of a site. It grows out of the thumbnail
// that was pressed and returns to it. The page that uses it keeps which photograph is open.
import { useEffect, useRef, useState } from 'react';
import { media, mediaThumb } from '@/lib/media';
import { motionTiming, reducedMotion } from '@/lib/motion';
import { useHorizontalSwipe } from './useHorizontalSwipe';
import styles from './PhotoViewer.module.css';

export interface ViewerPhoto {
  id: string;
  imageUrl: string;
  caption: string;
  link?: { href: string; label: string };
}

interface Props {
  photos: ViewerPhoto[];
  index: number;
  onChange: (id: string) => void;
  onClose: (id: string) => void;
  /** The element on the page that shows this photograph, if there is one. */
  thumbnail: (id: string) => HTMLElement | null;
}

/** Loads the full photograph as soon as a visitor points at its thumbnail, so that it opens sharp. */
export function prepare(imageUrl: string) {
  const image = new Image();
  image.src = media(imageUrl);
  image.decode().catch(() => { /* the viewer says so when it cannot be shown */ });
}

// The picture as it lies on the page: moved, scaled down and cut to the frame of the thumbnail.
function asThumbnail(picture: HTMLElement, thumbnail: HTMLElement): Keyframe | null {
  const from = thumbnail.getBoundingClientRect(), to = picture.getBoundingClientRect();
  if (!from.width || !to.width || from.bottom < 0 || from.top > innerHeight) return null;
  const image = thumbnail.querySelector('img');
  const ratio = image?.naturalWidth ? image.naturalWidth / image.naturalHeight : from.width / from.height;
  const width = Math.min(to.width, to.height * ratio);
  const scale = Math.max(from.width / width, from.height * ratio / width);
  const x = from.left + from.width / 2 - to.left - to.width / 2;
  const y = from.top + from.height / 2 - to.top - to.height / 2;
  return {
    transform: `translate(${x}px, ${y}px) scale(${scale})`,
    clipPath: `inset(${(to.height - from.height / scale) / 2}px ${(to.width - from.width / scale) / 2}px)`,
  };
}

export default function PhotoViewer({ photos, index, onChange, onClose, thumbnail }: Props) {
  const selected = photos[index];
  const dialog = useRef<HTMLDialogElement>(null);
  const picture = useRef<HTMLDivElement>(null);
  const direction = useRef(0);
  const closing = useRef(false);
  // The photograph that was open fades out under the next one.
  const [leaving, setLeaving] = useState<ViewerPhoto | null>(null);
  const swipe = useHorizontalSwipe(step);

  // Plays the movement between the thumbnail and the open picture; the rest of the viewer fades with it.
  function fly(back: boolean) {
    const viewer = dialog.current, frame = picture.current, thumb = thumbnail(selected.id);
    if (!viewer?.animate || !frame || !thumb || reducedMotion()) return null;
    const small = asThumbnail(frame, thumb);
    if (!small) return null;
    const options: KeyframeAnimationOptions = { ...motionTiming(viewer, '--motion-slower'), direction: back ? 'reverse' : 'normal', fill: 'both' };
    const flight = frame.animate([small, { transform: 'none', clipPath: 'inset(0)' }], options);
    const others = [...viewer.querySelectorAll('[data-around]')].map(part => part.animate({ opacity: [0, 1] }, options));
    others.push(viewer.animate({ opacity: [0, 1] }, { ...options, pseudoElement: '::backdrop' }));
    // The picture may leave its frame only while it moves.
    viewer.dataset.flying = 'true';
    return flight.finished.then(() => {
      if (back) return;
      [flight, ...others].forEach(run => run.cancel());
      delete viewer.dataset.flying;
    }, () => undefined);
  }

  useEffect(() => {
    const viewer = dialog.current;
    if (!viewer || viewer.open) return;
    viewer.showModal();
    // The window itself takes the focus: a button would get an outline at the first arrow key.
    viewer.focus();
    fly(false);
    // Only the first appearance opens the viewer. Changing the photograph keeps it open.
  }, []);

  // Both neighbours are ready before a button is pressed.
  useEffect(() => {
    for (const by of [1, -1]) prepare(photos[(index + by + photos.length) % photos.length].imageUrl);
  }, [photos, index]);

  // Moves to the next or previous photograph and starts again at the end.
  function step(by: number) {
    if (closing.current || photos.length < 2) return;
    direction.current = by;
    const next = (index + by + photos.length) % photos.length;
    setLeaving(reducedMotion() ? null : selected);
    onChange(photos[next].id);
  }

  async function close() {
    if (closing.current) return;
    closing.current = true;
    // After several steps the thumbnail may be far down the page behind the viewer.
    if (!reducedMotion()) thumbnail(selected.id)?.scrollIntoView({ block: 'nearest', behavior: 'instant' });
    await fly(true);
    dialog.current?.close();
    onClose(selected.id);
  }

  return (
    <dialog
      ref={dialog}
      tabIndex={-1}
      className={styles.dialog}
      aria-label="Photograph viewer"
      onClick={event => { if (event.target === event.currentTarget || event.target === event.currentTarget.firstElementChild) close(); }}
      onCancel={event => { event.preventDefault(); close(); }}
      onKeyDown={event => {
        if (event.key === 'ArrowRight') { event.preventDefault(); step(1); }
        if (event.key === 'ArrowLeft') { event.preventDefault(); step(-1); }
      }}
    >
      <div className={styles.viewer}>
        <div className={styles.toolbar} data-around>
          <span>{photos.length > 1 && `${index + 1} / ${photos.length}`}</span>
          {photos.length > 1 && <div className={styles.controls}>
            <button type="button" aria-label="Previous" onClick={() => step(-1)}>←</button>
            <button type="button" aria-label="Next" onClick={() => step(1)}>→</button>
          </div>}
          <button type="button" aria-label="Close" onClick={close}>×</button>
        </div>
        <div ref={picture} className={styles.frame}>
          {/* A new element per photograph, over its preview while it loads. The keys let the leaving one keep its element. */}
          {[leaving, selected].map(photo => photo && (photo !== leaving || photo.id !== selected.id) && (
            <div className={styles.picture} key={photo.id} data-direction={photo === leaving ? undefined : direction.current}
              data-leaving={photo === leaving ? '' : undefined} aria-hidden={photo === leaving || undefined}
              onAnimationEnd={() => { if (photo === leaving) setLeaving(null); }} {...swipe}>
              <img src={mediaThumb(photo.imageUrl)} alt="" onError={event => { event.currentTarget.hidden = true; }} />
              <img src={media(photo.imageUrl)} alt={photo.caption} decoding="async"
                onLoad={event => { event.currentTarget.dataset.ready = 'true'; }}
                onError={event => { event.currentTarget.hidden = true; }} />
              <span role="status" className={styles.unavailable}>Full photograph unavailable</span>
            </div>
          ))}
        </div>
        <div className={styles.caption} aria-live="polite" data-around>
          <p>{selected.caption}</p>
          {selected.link && <a href={selected.link.href}>{selected.link.label}</a>}
        </div>
      </div>
    </dialog>
  );
}
