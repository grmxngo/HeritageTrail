'use client';
// The gallery: moving columns, the filters and a grid of small previews. It keeps which photograph is open in the
// address, so an open photograph can be shared. The grid loads only the previews (mediaThumb); the full photograph
// is downloaded when a visitor points at it or opens it.
import { useSearchParams } from 'next/navigation';
import { memo, useMemo, useRef, useState } from 'react';
import FadeOnChange from '@/components/ui/FadeOnChange';
import PhotoViewer, { prepare } from '@/components/ui/PhotoViewer';
import type { GalleryItem } from '@/lib/api/contracts';
import { mediaThumb } from '@/lib/media';
import GalleryColumns from './GalleryColumns';
import styles from './GalleryCollection.module.css';

// Keep Back tied to the filter instead of creating one entry per photograph.
function show(id: string | null) {
  const url = new URL(window.location.href);
  if (id) url.searchParams.set('photo', id); else url.searchParams.delete('photo');
  window.history.replaceState(null, '', url);
}

const inGrid = (id: string) => document.getElementById('photo-' + id);

// A preview that fails to load becomes a short text instead of a broken image.
function Preview({ src, first }: { src: string; first: boolean }) {
  const [failed, setFailed] = useState(false);
  if (failed) return <span className="image-placeholder">Preview unavailable</span>;
  return <img src={src} alt="" width={640} height={480} loading={first ? 'eager' : 'lazy'}
    fetchPriority={first ? 'high' : 'auto'} decoding="async" onError={() => setFailed(true)} />;
}

// Changing the open photograph leaves the grid of thumbnails intact.
const PhotoGrid = memo(function PhotoGrid({ photos, onOpen }: { photos: GalleryItem[]; onOpen: (id: string, from: HTMLElement) => void }) {
  return (
    <div className={styles.grid}>
      {photos.map((item, index) => (
        <figure key={item.id} className={styles.item}>
          <button
            type="button"
            id={'photo-' + item.id}
            className={`zoom ${styles.imageButton}`}
            onPointerEnter={() => prepare(item.imageUrl)}
            onClick={event => onOpen(item.id, event.currentTarget)}
            aria-label="Enlarge photograph"
            aria-describedby={'gallery-caption-' + item.id}
          >
            {/* The preview is at most 640 px wide; width and height are stated so the layout does not jump. */}
            <Preview key={item.imageUrl} src={mediaThumb(item.imageUrl)} first={index === 0} />
          </button>
          <figcaption id={'gallery-caption-' + item.id}>{item.caption}</figcaption>
        </figure>
      ))}
    </div>
  );
});

export default function GalleryCollection({ items }: { items: GalleryItem[] }) {
  const params = useSearchParams();
  const asked = params.get('kind');
  const kind = asked === 'site' || asked === 'event' ? asked : '';
  const photos = useMemo(() => kind ? items.filter(item => item.refType === kind) : items, [items, kind]);
  const index = photos.findIndex(item => item.id === params.get('photo'));
  const viewed = useMemo(() => photos.map(({ id, imageUrl, caption, refUrl, refType }) => ({
    id, imageUrl, caption,
    link: refUrl ? { href: refUrl, label: refType === 'event' ? 'View programme' : 'Read the guide' } : undefined,
  })), [photos]);

  // The photograph can be opened from the columns or from the grid, and returns to where it came from.
  const pressed = useRef<{ id: string; from: HTMLElement } | null>(null);
  const open = useMemo(() => (id: string, from: HTMLElement) => { pressed.current = { id, from }; show(id); }, []);
  const thumbnail = (id: string) =>
    pressed.current?.id === id && pressed.current.from.isConnected ? pressed.current.from : inGrid(id);

  // Both collections are already in memory. Keep native link behaviour for
  // new tabs, and let Back restore the last filter without a server request.
  function filter(event: React.MouseEvent<HTMLAnchorElement>) {
    if (event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    const href = event.currentTarget.href;
    if (href !== window.location.href) window.history.pushState(null, '', href);
  }

  // Puts the focus back on the photograph that was open. The second half of a moving column is a copy without focus.
  function close(id: string) {
    const from = thumbnail(id);
    pressed.current = null;
    show(null);
    if (from && from.tabIndex >= 0) from.focus({ preventScroll: true });
    else inGrid(id)?.focus({ preventScroll: true });
  }

  return (
    <>
      <GalleryColumns photos={items} onOpen={open} still={index >= 0} />
      <nav id="photo-filters" className="filter-row" aria-label="Filter photographs">
        <a className="chip" onClick={filter} href="/gallery" aria-current={!kind ? 'true' : undefined}>All photographs</a>
        <a className="chip" onClick={filter} href="/gallery?kind=site" aria-current={kind === 'site' ? 'true' : undefined}>Heritage sites</a>
        <a className="chip" onClick={filter} href="/gallery?kind=event" aria-current={kind === 'event' ? 'true' : undefined}>Programmes</a>
        <span className="sr-only" aria-live="polite">{photos.length !== items.length && `${photos.length} of ${items.length} photographs`}</span>
      </nav>
      {!photos.length && <p>No photographs in this selection. <a href="/gallery">Show all photographs</a></p>}
      <FadeOnChange of={kind}><PhotoGrid photos={photos} onOpen={open} /></FadeOnChange>
      {index >= 0 && <PhotoViewer photos={viewed} index={index} onChange={show} onClose={close} thumbnail={thumbnail} />}
    </>
  );
}
