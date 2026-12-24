// Heritage Sites page: /sites. Search by name or country (?q=), filter by category (?category=), show only the
// other heritage locations (?associated=true), and page through the results (?page=). Every filter is a link, so a
// filtered list can be bookmarked and shared.

import { Fragment } from 'react';
import { redirect } from 'next/navigation';
import styles from './page.module.css';
import { fetchDirectory } from '@/lib/api';
import PageHeader from '@/components/ui/PageHeader';
import Link from 'next/link';
import { siteSearchUrl } from '@/features/sites/lib/site-search';
import FadeOnChange from '@/components/ui/FadeOnChange';
import SiteCard from '@/features/sites/components/SiteCard';
import Icon from '@/components/brand/Icon';
import { FIELD_LIMITS } from '@/lib/field-limits';

export const metadata = {
  title: 'Heritage Sites',
  description: 'Browse heritage sites worldwide by category, name or country.',
  alternates: { canonical: '/sites' },
};

export const dynamic = 'force-dynamic';

type DirectoryParams = Partial<Record<'category' | 'q' | 'associated' | 'page', string | string[]>>;

// Whole rows in the four, three and two columns of the card grid.
const SITES_PER_PAGE = '24';

// An address may repeat a filter. Only the first value counts.
const first = (value?: string | string[]) => Array.isArray(value) ? value[0] : value;

export default async function SitesPage({ searchParams }: { searchParams: Promise<DirectoryParams> }) {
  const sp = await searchParams;
  const associatedOnly = first(sp.associated) === 'true';
  const requested = Number(first(sp.page));
  const page = Number.isInteger(requested) && requested > 0 && requested <= 2147483647 ? requested : 1;
  const rawQuery = (first(sp.q) ?? '').replaceAll('\0', ' ');
  const active = first(sp.category);
  const queryClipped = rawQuery.length > FIELD_LIMITS.sites.q;
  const cleanQuery = queryClipped ? rawQuery.slice(0, FIELD_LIMITS.sites.q) : rawQuery;
  // The active filters and the page number are passed on to the API unchanged.
  const params = new URLSearchParams({ pageSize: SITES_PER_PAGE });
  if (active) params.set('category', active);
  if (cleanQuery) params.set('q', cleanQuery);
  if (associatedOnly) params.set('associated', 'true');
  if (page > 1) params.set('page', String(page));

  const { total, items, pageSize, categories, category, suggestions, programmes = [] } = await fetchDirectory(params);
  // Kept for building the paging links, which must keep the filters that are active.
  const filters = { query: cleanQuery || undefined, category: active, associated: associatedOnly ? 'true' : undefined, page };
  // The category has been renamed since this address was saved.
  if (active && category && category !== active) redirect(siteSearchUrl({ ...filters, category }));
  // A deletion or old bookmark may have removed the requested page, not its matches.
  const last = Math.max(1, Math.ceil(total / pageSize));
  if (page > last) redirect(siteSearchUrl({ ...filters, page: last }));
  const count = associatedOnly
    ? `${total} ${total === 1 ? 'place' : 'places'} linked with HeritageTrail`
    : `${total} ${total === 1 ? 'site' : 'sites'}`;
  // A search without a result repeats what was asked: No sites match “japan” in Forts.
  const asked = [cleanQuery.trim() && `“${cleanQuery.trim()}”`, active && `in ${active}`, associatedOnly && 'in Other heritage locations'].filter(Boolean).join(' ');

  return (
    <div>
      <PageHeader title="Heritage Sites" lede={total ? count : undefined} />

      <div className={styles.find}>
        <form method="GET" className={`search ${styles.searchForm}`} role="search">
          <input
            type="search"
            name="q"
            defaultValue={cleanQuery}
            // A new address brings a new field, so that dropping the words also empties it.
            key={cleanQuery}
            maxLength={FIELD_LIMITS.sites.q}
            placeholder="Search a place or country"
            aria-label="Search heritage sites"
          />
          {active ? <input type="hidden" name="category" value={active} /> : null}
          {associatedOnly ? <input type="hidden" name="associated" value="true" /> : null}
          <button type="submit">Search</button>
        </form>
        <nav aria-label="Filter by category" className="filter-row">
          <Link href={siteSearchUrl({ query: cleanQuery || undefined })} className="chip" aria-current={!active && !associatedOnly ? 'true' : undefined}>All</Link>
          {categories.map(c => (
            <Link
              key={c.id}
              href={siteSearchUrl({ query: filters.query, category: c.name, associated: filters.associated })}
              className="chip"
              aria-current={active === c.name ? 'true' : undefined}
            >
              {c.name}
            </Link>
          ))}
          <Link
            href={siteSearchUrl({ query: filters.query, category: active, associated: associatedOnly ? undefined : 'true' })}
            className="chip"
            aria-current={associatedOnly ? 'true' : undefined}
          >
            Other heritage locations
          </Link>
          {/* The words that are searched for can be dropped without losing the category. */}
          {cleanQuery.trim() && (
            <Link href={siteSearchUrl({ category: active, associated: filters.associated })} className={`chip ${styles.words}`}
              aria-label={`Remove the search ${cleanQuery}`}>
              {cleanQuery}<Icon name="close" size={18} />
            </Link>
          )}
        </nav>
      </div>
      {queryClipped ? (
        <p className="lede" role="status">Showing matches for the first {FIELD_LIMITS.sites.q} characters.</p>
      ) : null}

      <FadeOnChange of={params.toString()}>
        {programmes.length > 0 && <p role="status">{programmes.length === 1 ? 'Programme' : 'Programmes'}: {programmes.map((item, at) => (
          <Fragment key={item.slug}>{at > 0 && ', '}<a href={'/events/' + item.slug}>{item.title}</a></Fragment>
        ))}</p>}
        {items.length === 0 ? (
          <div className={styles.none} role="status">
            <p>No sites match {asked || 'these filters'}.</p>
            {suggestions.length > 0 && <p>Did you mean {suggestions.map((site, at) => (
              <Fragment key={site.slug}>{at > 0 && (at === suggestions.length - 1 ? ' or ' : ', ')}<a href={'/sites/' + site.slug}>{site.name}</a></Fragment>
            ))}?</p>}
            {cleanQuery.trim() && (active || associatedOnly) && (
              <Link className="btn" href={siteSearchUrl({ query: cleanQuery })}>Search all sites</Link>
            )}
            <a className="btn btn-ghost" href="/sites">Clear search and filters</a>
          </div>
        ) : (
          <section aria-labelledby="sites-results-heading">
            <h2 id="sites-results-heading" className="sr-only">Matching heritage sites</h2>
            <div className={`cards ${styles.results}`}>
              {items.map(site => <SiteCard key={site.id} site={site} />)}
            </div>
          </section>
        )}
      </FadeOnChange>
      {total > pageSize && <nav className="pagination" aria-label="Results pages">
        {page > 1 ? <Link className="btn btn-ghost" href={siteSearchUrl({ ...filters, page: page - 1 })}>← Previous</Link> : <span />}
        <span>Page {page} of {Math.ceil(total / pageSize)}</span>
        {page * pageSize < total ? <Link className="btn btn-ghost" href={siteSearchUrl({ ...filters, page: page + 1 })}>Next →</Link> : <span />}
      </nav>}
    </div>
  );
}
