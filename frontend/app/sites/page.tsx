// Heritage Sites page: /sites. Search by name or country (?q=), filter by category (?category=), show only the
// associated locations (?associated=true), and page through the results (?page=). Every filter is a link, so a
// filtered list can be bookmarked and shared.

import styles from './page.module.css';
import { fetchSites, fetchCategories } from '@/lib/api';
import { coverImage } from '@/features/sites/lib/cover-image';
import { mediaThumb } from '@/lib/api';
import PageHeader from '@/components/ui/PageHeader';
import Link from 'next/link';
import { siteSearchUrl } from '@/features/sites/lib/site-search';
import Icon, { categoryIcon } from '@/components/brand/Icon';
import { FIELD_LIMITS } from '@/lib/field-limits';

export const metadata = {
  title: 'Heritage Sites',
  description: 'Browse heritage sites worldwide by category, name, or location, and explore associated cultural places.',
  alternates: { canonical: '/sites' },
};

export const dynamic = 'force-dynamic';

export default async function SitesPage({ searchParams }: { searchParams: Promise<{ category?: string; q?: string; associated?: string; page?: string }> }) {
  const sp = await searchParams;
  const associatedOnly = sp.associated === 'true';
  const page = Math.max(1, Number.parseInt(sp.page ?? '', 10) || 1);
  const rawQuery = sp.q ?? '';
  const queryClipped = rawQuery.length > FIELD_LIMITS.sites.q;
  const cleanQuery = queryClipped ? rawQuery.slice(0, FIELD_LIMITS.sites.q) : rawQuery;
  // The active filters and the page number are passed on to the API unchanged.
  const params = new URLSearchParams();
  if (sp.category) params.set('category', sp.category);
  if (cleanQuery) params.set('q', cleanQuery);
  if (associatedOnly) params.set('associated', 'true');
  if (page > 1) params.set('page', String(page));

  const [{ total, items, pageSize }, categories] = await Promise.all([
    fetchSites(params.toString() || undefined),
    fetchCategories(),
  ]);
  // Kept for building the paging links, which must keep the filters that are active.
  const active = sp.category;
  const filters = { query: cleanQuery || undefined, category: active, associated: associatedOnly ? 'true' : undefined, page };
  const lede = associatedOnly
    ? `${total} historical and cultural location${total === 1 ? '' : 's'} associated with the organisation.`
    : `${total} site${total === 1 ? '' : 's'} — search by name or filter by category.`;

  return (
    <div>
      <PageHeader eyebrow="Directory · Worldwide" title="Heritage Sites" lede={lede} />

      <form method="GET" className={styles.searchForm} role="search">
        <input
          type="search"
          name="q"
          defaultValue={cleanQuery}
          maxLength={FIELD_LIMITS.sites.q}
          placeholder="Search by name or country…"
          aria-label="Search heritage sites"
          className={styles.searchInput}
        />
        {active ? <input type="hidden" name="category" value={active} /> : null}
        {associatedOnly ? <input type="hidden" name="associated" value="true" /> : null}
        <button type="submit" className="btn btn-ghost">Search</button>
      </form>
      {queryClipped ? (
        <p className="lede" role="status">Showing matches for the first {FIELD_LIMITS.sites.q} characters.</p>
      ) : null}

      <nav aria-label="Filter by category" className={styles.filters}>
        <Link href={siteSearchUrl({ query: cleanQuery || undefined })} className="chip" aria-current={!active && !associatedOnly ? 'true' : undefined}>All</Link>
        {categories.map(c => (
          <Link
            key={c.id}
            href={siteSearchUrl({ query: cleanQuery || undefined, category: c.name })}
            className="chip"
            aria-current={active === c.name ? 'true' : undefined}
          >
            <Icon name={categoryIcon(c.name)} />{c.name}
          </Link>
        ))}
        <Link
          href={siteSearchUrl({ query: cleanQuery || undefined, associated: 'true' })}
          className="chip"
          aria-current={associatedOnly ? 'true' : undefined}
        >
          Other heritage locations
        </Link>
      </nav>

      {items.length === 0 ? (
        <p className="lede">No places match these filters. <Link href="/sites">Clear search and filters</Link></p>
      ) : (
        <section aria-labelledby="sites-results-heading">
          <h2 id="sites-results-heading" className="sr-only">Matching heritage sites</h2>
          <div className={styles.directory}>
            {items.map((site, index) => {
              const image = coverImage(site);
              return (
                <a key={site.id} href={'/sites/' + site.slug} className={`site-card ${styles.row}`}>
                  <span className={styles.number}>{String((page - 1) * pageSize + index + 1).padStart(2, '0')}</span>
                  {image ? <img src={mediaThumb(image)} loading="lazy" alt="" /> : <span className={styles.missing}>No photograph</span>}
                  <div>
                    <span className="eyebrow">{site.category}{site.isAssociated ? ' · Associated' : ''}</span>
                    <h3>{site.name}</h3>
                    <span>{site.location}</span>
                  </div>
                  <p>{site.historicalBackground}</p>
                  <span className={styles.arrow} aria-hidden="true">↗</span>
                </a>
              );
            })}
          </div>
        </section>
      )}
      {total > pageSize && <nav className="pagination" aria-label="Results pages">
        {page > 1 ? <Link className="btn btn-ghost" href={siteSearchUrl({ ...filters, page: page - 1 })}>← Previous</Link> : <span />}
        <span>Page {page} of {Math.ceil(total / pageSize)}</span>
        {page * pageSize < total ? <Link className="btn btn-ghost" href={siteSearchUrl({ ...filters, page: page + 1 })}>Next →</Link> : <span />}
      </nav>}
    </div>
  );
}
