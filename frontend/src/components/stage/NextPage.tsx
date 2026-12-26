import type { ReactNode } from 'react';
import PublicationImage from '@/components/ui/PublicationImage';
import { coverSizes, imageProps } from '@/lib/media';
import type { StagePhoto } from './Stage';

/** A photograph across the page that leads on: it becomes the cover of the page it opens. */
export default function NextPage({ href, label, name, photo, photoKey }: {
  href: string; label: ReactNode; name: string; photo?: StagePhoto; photoKey?: string;
}) {
  return (
    <a className="next-page" href={href} data-photo={photoKey}>
      <span className="carry">
        {photo && <PublicationImage {...imageProps(photo.src)} alt="" fill sizes={coverSizes} style={{ objectPosition: photo.focus }} />}
      </span>
      <small>{label}</small>
      <span className="name">{name}</span>
    </a>
  );
}
