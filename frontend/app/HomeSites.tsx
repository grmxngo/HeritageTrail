'use client';

import { type CSSProperties, type ReactNode, useEffect, useRef, useState } from 'react';
import Link from 'next/link';
import Icon from '@/components/brand/Icon';
import { mediaThumb } from '@/lib/media';
import { FIELD_LIMITS } from '@/lib/field-limits';
import { siteSearchUrl } from '@/features/sites/lib/site-search';
import styles from './page.module.css';

type Suggestion = { slug: string; name: string; location: string; image?: string };
const normalize = (value: string) => value.trim().toLowerCase();

// Desktop stacks the photographs at one sticky position. Observe the corresponding
// captions, which remain in document order, so distant chapters don't all load at once.
export function FeaturedPlace({ index, href, photo, children }: {
  index: number;
  href: string;
  photo: ReactNode;
  children: ReactNode;
}) {
  const caption = useRef<HTMLAnchorElement>(null);
  const [nearby, setNearby] = useState(index === 0);
  const chapter = { '--chapter': '--place-' + index } as CSSProperties;

  useEffect(() => {
    if (nearby || !caption.current) return;
    if (!('IntersectionObserver' in window)) {
      setNearby(true);
      return;
    }
    const observer = new IntersectionObserver(([entry]) => {
      if (entry.isIntersecting) setNearby(true);
    }, { rootMargin: '480px 0px' });
    observer.observe(caption.current);
    return () => observer.disconnect();
  }, [nearby]);

  return (
    <>
      <a href={href} className={styles.placeImage} style={chapter} aria-hidden="true" tabIndex={-1}>
        {nearby ? photo : <noscript>{photo}</noscript>}
      </a>
      <Link ref={caption} href={href} className={styles.placeCaption} style={chapter} prefetch={false}>
        {children}
      </Link>
    </>
  );
}

export default function HomeSites({ sites, children }: { sites: Suggestion[]; children: React.ReactNode }) {
  const [value, setValue] = useState('');
  const query = normalize(value);
  const matches = query ? sites.filter(site =>
    normalize(site.name).includes(query) || normalize(site.location).includes(query)) : [];

  return (
    <section id="discover" className={styles.discover} aria-labelledby="discover-title">
      <div className={styles.heading}>
        <h2 id="discover-title">{query ? 'Search results' : 'Featured places'}</h2>
        <form action="/sites" method="GET" role="search" className={styles.search}>
          <label className="sr-only" htmlFor="home-search">Search heritage sites</label>
          <input id="home-search" type="search" name="q" maxLength={FIELD_LIMITS.sites.q}
            placeholder="Place or country" value={value} onChange={event => setValue(event.target.value)}
            onKeyDown={event => { if (event.key === 'Escape' && !event.nativeEvent.isComposing) setValue(''); }} />
          <button type="submit" aria-label="Search heritage sites"><Icon name="search" /></button>
        </form>
      </div>
      <div role="status" className={query && !matches.length ? undefined : 'sr-only'}>
        {query && (matches.length ? matches.length + ' matching sites' : 'No matching sites. Try another place or country.')}
      </div>
      {!query ? children : (
        <div className={styles.matches}>
          {matches.slice(0, 4).map(site => (
            <Link prefetch={false} href={'/sites/' + site.slug} key={site.slug}>
              {site.image && <img src={mediaThumb(site.image)} alt="" width={86} height={64} />}
              <span>{site.name}<small>{site.location}</small></span>
              <span aria-hidden="true">↗</span>
            </Link>
          ))}
        </div>
      )}
      {matches.length > 4
        ? <Link prefetch={false} href={siteSearchUrl({ query: value.trim() })} className="text-link">All results →</Link>
        : <Link prefetch={false} href="/sites" className="text-link">All {sites.length} sites →</Link>}
    </section>
  );
}
