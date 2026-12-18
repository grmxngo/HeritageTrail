'use client';

import Icon from '@/components/brand/Icon';
import { useState } from 'react';
import { media } from '@/lib/media';
import type { filmDetails } from '@/features/sites/films';
import styles from './story.module.css';

type Props = { path: string; name: string; film: ReturnType<typeof filmDetails> };

export default function SiteFilm({ path, name, film }: Props) {
  const subtitles = film?.kind === 'subtitles';
  const poster = film ? media(path.replace(/\.webm$/, '.webp')) : undefined;
  const [requested, setRequested] = useState(false);

  return (
    <figure className={styles.film}>
      {/* Initialise native controls only when the visitor plays the film.
          The link also opens the media directly if scripting is unavailable. */}
      {poster && !requested ? (
        <a className={styles.preview} href={media(path)} aria-label={'Play ' + (film?.title ?? name)}
          onClick={event => {
            if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
            event.preventDefault();
            setRequested(true);
          }}>
          <img src={poster} width={640} height={360} alt="" decoding="async" loading="lazy" />
          <Icon name="play" />
        </a>
      ) : (
        <video controls playsInline preload="none" src={media(path)} poster={poster}
          aria-label={film?.title ?? name} autoPlay={requested}
          ref={node => { if (requested) node?.focus({ preventScroll: true }); }}>
          {film && <track kind={subtitles ? 'subtitles' : 'captions'} src={film.track}
            srcLang="en" label="English" default={subtitles} />}
          <a href={media(path)}>Open video</a>
        </video>
      )}
      {film && (
        <figcaption>
          {film.title}
          <small>
            {film.edition} · <a href={film.source}>{film.author}</a> · <a href={film.licenseUrl}>{film.license}</a>
          </small>
        </figcaption>
      )}
    </figure>
  );
}
