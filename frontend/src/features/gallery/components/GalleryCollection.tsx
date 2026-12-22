'use client';
// The gallery: a grid of small previews and a full-screen viewer. It is a client component because it keeps
// which photograph is open and reacts to clicks and arrow keys. The grid loads only the previews
// (mediaThumb); the full photograph is downloaded when a visitor opens it.
import { useSearchParams } from 'next/navigation';
import { useHorizontalSwipe } from '@/components/ui/useHorizontalSwipe';
import { memo, useEffect, useMemo, useRef, useState } from 'react';
import type { GalleryItem } from '@/lib/api/contracts';
import { media, mediaThumb } from '@/lib/media';
import styles from './GalleryCollection.module.css';

// Keep Back tied to the filter instead of creating one entry per photograph.
function show(id: string) {
  const url = new URL(window.location.href);
  url.searchParams.set('photo', id);
  window.history.replaceState(null, '', url);
}

function Preview({ src, first }: { src: string; first: boolean }) {
  const [failed, setFailed] = useState(false);
  if (failed) return <span className="image-placeholder">Preview unavailable</span>;
  return <img src={src} alt="" width={640} height={480} loading={first ? 'eager' : 'lazy'}
    fetchPriority={first ? 'high' : 'auto'} decoding="async" onError={() => setFailed(true)} />;
}

// Changing the open photograph leaves the grid of thumbnails intact.
const PhotoGrid = memo(function PhotoGrid({ photos }: { photos: GalleryItem[] }) {
  return (
    <div className={styles.grid}>
      {photos.map((item, index) => {
        const captionId = `gallery-caption-${item.id}`;
        return (
          <figure key={item.id} className={`${styles.item} gallery-item`}>
            <button
              type="button"
              id={'photo-' + item.id}
              className={styles.imageButton}
              onClick={() => show(item.id)}
              aria-label="Enlarge photograph"
              aria-describedby={captionId}
            >
              {/* The preview is at most 640 px wide; width and height are stated so the layout does not jump. */}
              <Preview key={item.imageUrl} src={mediaThumb(item.imageUrl)} first={index === 0} />
              <span className={styles.enlarge} aria-hidden="true">⤢</span>
            </button>
            <figcaption id={captionId} className={styles.meta}>
              <span>{item.caption}</span>
              {item.refUrl ? (
                <a href={item.refUrl} className={styles.refLink}>
                  {item.refType === 'event' ? 'View programme' : 'Explore site'} →
                </a>
              ) : null}
            </figcaption>
          </figure>
        );
      })}
    </div>
  );
});

export default function GalleryCollection({ items }: { items: GalleryItem[] }) {
  const params = useSearchParams();
  const kind = params.get('kind');
  const photos = useMemo(() => kind === 'site' || kind === 'event' ? items.filter(item => item.refType === kind) : items, [items, kind]);
  const index = photos.findIndex(item => item.id === params.get('photo'));
  const selected = photos[index];
  const dialog = useRef<HTMLDialogElement>(null);

  const [direction, setDirection] = useState(0);
  const swipe = useHorizontalSwipe(step);

  useEffect(() => {
    const viewer = dialog.current;
    if (!selected || !viewer || viewer.open) return;
    viewer.showModal();

    // Only measure at open. A deep link has no visible thumbnail to expand from.
    if (!viewer.animate || matchMedia('(prefers-reduced-motion: reduce)').matches) return;
    const from = document.getElementById('photo-' + selected.id)?.getBoundingClientRect();
    if (!from || from.bottom < 0 || from.top > innerHeight) return;
    const to = viewer.getBoundingClientRect();
    const x = from.left + from.width / 2 - to.left - to.width / 2;
    const y = from.top + from.height / 2 - to.top - to.height / 2;
    const scale = Math.min(from.width / to.width, from.height / to.height, .9);
    viewer.animate([
      { transform: `translate(${x}px, ${y}px) scale(${scale})`, opacity: .55 },
      { transform: 'none', opacity: 1 },
    ], { duration: 420, easing: getComputedStyle(viewer).getPropertyValue('--ease-out').trim() });
  }, [selected]);

  // Both collections are already in memory. Keep native link behaviour for
  // new tabs, and let Back restore the last filter without a server request.
  function filter(event: React.MouseEvent<HTMLAnchorElement>) {
    if (event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    const href = event.currentTarget.href;
    if (href !== window.location.href) window.history.pushState(null, '', href);
  }

  function step(direction: number) {
    setDirection(direction);
    show(photos[(index + direction + photos.length) % photos.length].id);
  }

  function close() {
    setDirection(0);
    dialog.current?.close();
    const url = new URL(window.location.href);
    url.searchParams.delete('photo');
    window.history.replaceState(null, '', url);
    document.getElementById('photo-' + selected.id)?.focus();
  }

  return (
    <>
      <nav id="photo-filters" className="filter-row" aria-label="Filter photographs">
        <a className="chip" onClick={filter} href="/gallery" aria-current={!['site', 'event'].includes(kind || '') ? 'true' : undefined}>All photographs</a>
        <a className="chip" onClick={filter} href="/gallery?kind=site" aria-current={kind === 'site' ? 'true' : undefined}>Heritage sites</a>
        <a className="chip" onClick={filter} href="/gallery?kind=event" aria-current={kind === 'event' ? 'true' : undefined}>Programmes</a>
        <span aria-live="polite">{photos.length !== items.length && `${photos.length} of ${items.length}`}</span>
      </nav>
      {!photos.length && <p>No photographs in this selection. <a href="/gallery">Show all photographs</a></p>}
      {kind === 'event' && <p>Programme images illustrate the venues. See each caption for the subject.</p>}
      <PhotoGrid photos={photos} />
      {photos.length > 6 && <a className="btn btn-ghost" href="#photo-filters">Back to photo filters ↑</a>}

      {selected && (
        <dialog
          ref={dialog}
          className={styles.dialog}
          aria-label="Photograph viewer"
          onClick={(event) => { if (event.target === event.currentTarget || event.target === event.currentTarget.firstElementChild) close(); }}
          onCancel={event => { event.preventDefault(); close(); }}
          onKeyDown={(event) => {
            if (event.key === 'ArrowRight') { event.preventDefault(); step(1); }
            if (event.key === 'ArrowLeft') { event.preventDefault(); step(-1); }
          }}
        >
          <div className={styles.viewer}>
            <div className={styles.toolbar}>
              <span>{String(index + 1).padStart(2, '0')} / {photos.length}</span>
              {photos.length > 1 && <div className={styles.controls}>
                <button aria-label="Previous" onClick={() => step(-1)}>←</button>
                <button aria-label="Next" onClick={() => step(1)}>→</button>
              </div>}
              <button autoFocus aria-label="Close" onClick={close}>×</button>
            </div>
            {/* A new element per photograph, so the previous one is never shown while the next one loads.
                It exists only while the viewer is open: the full photograph is not downloaded before that. */}
            <div className={styles.picture} key={selected.id} data-direction={direction} {...swipe}>
              <img src={mediaThumb(selected.imageUrl)} alt="" onError={event => { event.currentTarget.hidden = true; }} />
              <img src={media(selected.imageUrl)} alt={selected.caption} decoding="async"
                onLoad={event => { event.currentTarget.dataset.ready = 'true'; }}
                onError={event => { event.currentTarget.hidden = true; }} />
              <span role="status" className={styles.unavailable}>Full photograph unavailable</span>
            </div>
            <div className={styles.caption} aria-live="polite">
              <div>
                <p>{selected.caption}</p>
                {selected.refUrl ? (
                  <a href={selected.refUrl} className={styles.viewerLink}>
                    {selected.refType === 'event' ? 'View programme' : 'Explore site'} →
                  </a>
                ) : null}
              </div>
            </div>
          </div>
        </dialog>
      )}
    </>
  );
}
