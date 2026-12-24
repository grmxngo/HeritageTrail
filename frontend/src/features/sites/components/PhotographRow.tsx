'use client';
import { useRef, useState } from 'react';
import PhotoViewer, { prepare, type ViewerPhoto } from '@/components/ui/PhotoViewer';
import PublicationImage from '@/components/ui/PublicationImage';
import { imageProps } from '@/lib/media';
import styles from './SitePhotographs.module.css';

export default function PhotographRow({ photos }: { photos: ViewerPhoto[] }) {
  const [open, setOpen] = useState<string | null>(null);
  const buttons = useRef(new Map<string, HTMLButtonElement>());
  const thumbnail = (id: string) => buttons.current.get(id) ?? null;
  const index = photos.findIndex(photo => photo.id === open);

  return <>
    <ul className={styles.row}>
      {photos.map(({ id, imageUrl, caption }) => (
        <li key={id}>
          <button type="button" className="zoom" aria-label={'Enlarge: ' + caption}
            ref={element => { if (element) buttons.current.set(id, element); else buttons.current.delete(id); }}
            onPointerEnter={() => prepare(imageUrl)} onClick={() => setOpen(id)}>
            <PublicationImage {...imageProps(imageUrl)} alt={caption} width={640} height={480} sizes="(max-width: 800px) 50vw, 33vw" />
          </button>
        </li>
      ))}
    </ul>
    {index >= 0 && <PhotoViewer photos={photos} index={index} onChange={setOpen} thumbnail={thumbnail}
      onClose={id => { setOpen(null); thumbnail(id)?.focus({ preventScroll: true }); }} />}
  </>;
}
