'use client';

import { type ReactNode, useEffect, useState } from 'react';
import Link from 'next/link';
import Icon from '@/components/brand/Icon';
import PublicationImage from '@/components/ui/PublicationImage';
import { fetchSites, type Site } from '@/lib/api';
import { coverImage } from '@/features/sites/lib/cover-image';
import { thumbnailProps } from '@/lib/media';
import { FIELD_LIMITS } from '@/lib/field-limits';
import { siteSearchUrl } from '@/features/sites/lib/site-search';
import styles from './Home.module.css';

type Suggestions = { query: string; items: Site[]; total: number; failed?: boolean };

// Keep the featured cards on the server. Only search suggestions need client state.
export default function HomeSites({ siteCount, children }: { siteCount: number; children: ReactNode }) {
  const [value, setValue] = useState('');
  const [result, setResult] = useState<Suggestions>();
  const query = value.trim();
  // Never offer a link from a previous query while another request is pending.
  const current = query && result?.query === query ? result : undefined;
  useEffect(() => {
    setResult(undefined);
    if (!query) return;
    const controller = new AbortController();
    const timer = window.setTimeout(async () => {
      try {
        const params = new URLSearchParams({ q: query, pageSize: '4' });
        const response = await fetchSites(params.toString(), AbortSignal.any([controller.signal, AbortSignal.timeout(8000)]));
        if (!controller.signal.aborted) setResult({ ...response, query });
      } catch {
        if (!controller.signal.aborted) setResult({ query, items: [], total: 0, failed: true });
      }
    }, 180);
    return () => { window.clearTimeout(timer); controller.abort(); };
  }, [query]);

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
      <div role="status" className={query && !current?.total ? undefined : 'sr-only'}>
        {query && (!current ? 'Searching…' : current.failed ? 'Suggestions unavailable. Press Enter to search the directory.'
          : current.total ? current.total + (current.total === 1 ? ' matching site' : ' matching sites')
          : 'No matching sites. Try another place or country.')}
      </div>
      {!query ? children : (
        <div className={styles.matches}>
          {current?.items.map(site => {
            const image = coverImage(site);
            return <Link prefetch={false} href={'/sites/' + site.slug} key={site.slug}>
              {image && <PublicationImage {...thumbnailProps(image)} alt="" width={86} height={64} />}
              <span>{site.name}<small>{site.location}</small></span>
              <span aria-hidden="true">↗</span>
            </Link>;
          })}
        </div>
      )}
      {query && current && (current.total > 4 || current.failed)
        ? <Link prefetch={false} href={siteSearchUrl({ query: value.trim() })} className="text-link">All results →</Link>
        : <Link prefetch={false} href="/sites" className="text-link">All {siteCount} sites →</Link>}
    </section>
  );
}
