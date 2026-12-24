// Parts that every page with a pinned photograph shares. Their styles are in styles/stage.css.
import type { ReactNode } from 'react';
import PublicationImage from '@/components/ui/PublicationImage';
import { coverSizes, imageProps } from '@/lib/media';
import type { StagePhoto } from './Stage';

/** Links to the sections of a page. The row stays under the header and marks where the reader is. */
export function Sections({ items, title, label }: { items: { id: string; name: string }[]; title?: string; label: string }) {
  return (
    <nav className="sections" aria-label={label}>
      {title && <b>{title}</b>}
      {items.map(({ id, name }) => <a key={id} href={'#' + id}>{name}</a>)}
      <i aria-hidden="true" />
    </nav>
  );
}

/** A list along a line: years of a place, stops of a walk, people of a team. The line fills while reading. */
export function Years({ items, ordered = true }: {
  items: { title: string; label?: string; text: ReactNode; photo?: string }[]; ordered?: boolean;
}) {
  const List = ordered ? 'ol' : 'ul';
  return (
    <List className="years">
      {items.map((item, at) => (
        <li key={at} {...(item.photo ? { 'data-step': '', 'data-photo': item.photo } : {})}>
          <b>{item.title}</b>
          {item.label && <strong>{item.label}</strong>}
          <span>{item.text}</span>
        </li>
      ))}
    </List>
  );
}

/** The last thing on a page: its photograph becomes the cover of the page it opens. */
export function NextPage({ href, label, name, photo, photoKey }: {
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
