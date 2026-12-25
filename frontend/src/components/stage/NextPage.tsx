import PublicationImage from '@/components/ui/PublicationImage';
import { coverSizes, imageProps } from '@/lib/media';
import type { StagePhoto } from './Stage';

/** The last thing on a page: its photograph becomes the cover of the page it opens. */
export default function NextPage({ href, label, name, photo, photoKey }: {
  href: string; label: string; name: string; photo?: StagePhoto; photoKey?: string;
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
