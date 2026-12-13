'use client';
// The gallery: a grid of small previews and a full-screen viewer. It is a client component because it keeps
// which photograph is open and reacts to clicks and arrow keys. The grid loads only the previews
// (mediaThumb); the full photograph is downloaded when a visitor opens it.
import { useRef, useState } from 'react';
import Link from 'next/link';
import type { GalleryItem } from '@/lib/api/contracts';
import { media, mediaThumb } from '@/lib/api';
import styles from './GalleryCollection.module.css';

export default function GalleryCollection({ items }: { items: GalleryItem[] }) {
  const dialog = useRef<HTMLDialogElement>(null);
  // Which photograph the viewer shows, and whether it is open.
  const [index, setIndex] = useState(0);
  const [open, setOpen] = useState(false);
  const selected = items[index];

  // Opens the viewer on one photograph. showModal() puts the dialog on top and makes the rest inert.
  function show(at: number) {
    setIndex(at);
    setOpen(true);
    dialog.current?.showModal();
  }

  // Moves to the neighbour, wrapping around at both ends.
  function step(direction: number) {
    setIndex((current) => (current + direction + items.length) % items.length);
  }

  function close() {
    dialog.current?.close();
    setOpen(false);
  }

  return (
    <>
      <div className={styles.grid}>
        {items.map((item, at) => {
          const captionId = `gallery-caption-${item.id}`;
          return (
            <figure key={item.id} className={`${styles.item} gallery-item`}>
              <button
                type="button"
                className={styles.imageButton}
                onClick={() => show(at)}
                aria-label="Enlarge photograph"
                aria-describedby={captionId}
              >
                {/* The preview is at most 640 px wide; width and height are stated so the layout does not jump. */}
                <img
                  src={mediaThumb(item.imageUrl)}
                  alt=""
                  width={640}
                  height={480}
                  loading="lazy"
                  decoding="async"
                />
                <span className={styles.enlarge} aria-hidden="true">View photograph</span>
              </button>
              <figcaption id={captionId} className={styles.meta}>
                <span>{item.caption}</span>
                {item.refUrl ? (
                  <Link href={item.refUrl} className={styles.refLink}>
                    {item.refType === 'event' ? 'View programme' : 'Explore site'} →
                  </Link>
                ) : null}
              </figcaption>
            </figure>
          );
        })}
      </div>

      {selected && (
        <dialog
          ref={dialog}
          className={styles.dialog}
          aria-label="Photograph viewer"
          onClick={(event) => { if (event.target === event.currentTarget) close(); }}
          onClose={() => setOpen(false)}
          onKeyDown={(event) => {
            if (event.key === 'ArrowRight') { event.preventDefault(); step(1); }
            if (event.key === 'ArrowLeft') { event.preventDefault(); step(-1); }
          }}
        >
          <div className={styles.viewer}>
            <div className={styles.toolbar}>
              <span>{index + 1} / {items.length}</span>
              <button autoFocus onClick={close}>Close</button>
            </div>
            {/* A new element per photograph, so the previous one is never shown while the next one loads.
                It exists only while the viewer is open: the full photograph is not downloaded before that. */}
            {open && <img key={selected.id} src={media(selected.imageUrl)} alt={selected.caption} />}
            <div className={styles.caption} aria-live="polite">
              <div>
                <p>{selected.caption}</p>
                {selected.refUrl ? (
                  <Link href={selected.refUrl} className={styles.viewerLink} onClick={close}>
                    {selected.refType === 'event' ? 'View programme' : 'Explore site'} →
                  </Link>
                ) : null}
              </div>
              <div className={styles.controls}>
                <button onClick={() => step(-1)}>Previous</button>
                <button onClick={() => step(1)}>Next</button>
              </div>
            </div>
          </div>
        </dialog>
      )}
    </>
  );
}
