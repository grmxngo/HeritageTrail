// Heritage Sites page: /sites. Search by name or country (?q=), filter by category (?category=), show only the
// other heritage locations (?associated=true), and page through the results (?page=). Every filter is a link, so a
// filtered list can be bookmarked and shared.

import { redirect } from 'next/navigation';
import styles from './page.module.css';
import { fetchDirectory } from '@/lib/api';
import PublicationImage from '@/components/ui/PublicationImage';
import { thumbnailProps } from '@/lib/media';
import { coverImage } from '@/features/sites/lib/cover-image';
import PageHeader from '@/components/ui/PageHeader';
import Link from 'next/link';
import { siteSearchUrl } from '@/features/sites/lib/site-search';
import { OTHER_LOCATIONS_NOTE } from '@/features/sites/lib/other-locations';
import Icon, { categoryIcon } from '@/components/brand/Icon';
import { FIELD_LIMITS } from '@/lib/field-limits';

export const metadata = {
  title: 'Heritage Sites',
  description: 'Browse heritage sites worldwide by category, name or country.',
  alternates: { canonical: '/sites' },
};

export const dynamic = 'force-dynamic';

type DirectoryParams = Partial<Record<'category' | 'q' | 'associated' | 'page', string | string[]>>;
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
  const params = new URLSearchParams();
  if (active) params.set('category', active);
  if (cleanQuery) params.set('q', cleanQuery);
  if (associatedOnly) params.set('associated', 'true');
  if (page > 1) params.set('page', String(page));

  const { total, items, pageSize, categories } = await fetchDirectory(params);
  // Kept for building the paging links, which must keep the filters that are active.
  const filters = { query: cleanQuery || undefined, category: active, associated: associatedOnly ? 'true' : undefined, page };
  // A deletion or old bookmark may have removed the requested page, not its matches.
  const last = Math.max(1, Math.ceil(total / pageSize));
  if (page > last) redirect(siteSearchUrl({ ...filters, page: last }));
  const lede = associatedOnly
    ? `${total} location${total === 1 ? '' : 's'}. ${OTHER_LOCATIONS_NOTE}`
    : `${total} site${total === 1 ? '' : 's'}`;

  return (
    <div>
      <PageHeader title="Heritage Sites" lede={lede} />

      <form method="GET" className={styles.searchForm} role="search">
        <input
          type="search"
          name="q"
          defaultValue={cleanQuery}
          maxLength={FIELD_LIMITS.sites.q}
          placeholder="Name or country"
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

      <nav aria-label="Filter by category" className="filter-row">
        <Link href={siteSearchUrl({ query: cleanQuery || undefined })} className="chip" aria-current={!active && !associatedOnly ? 'true' : undefined}>All</Link>
        {categories.map(c => (
          <Link
            key={c.id}
            href={siteSearchUrl({ query: filters.query, category: c.name, associated: filters.associated })}
            className="chip"
            aria-current={active === c.name ? 'true' : undefined}
          >
            <Icon name={categoryIcon(c.name)} />{c.name}
          </Link>
        ))}
        <Link
          href={siteSearchUrl({ query: filters.query, category: active, associated: associatedOnly ? undefined : 'true' })}
          className="chip"
          aria-current={associatedOnly ? 'true' : undefined}
        >
          Other heritage locations
        </Link>
      </nav>

      {items.length === 0 ? (
        <p className="lede">No sites match these filters. <a href="/sites">Clear search and filters</a></p>
      ) : (
        <section aria-labelledby="sites-results-heading">
          <h2 id="sites-results-heading" className="sr-only">Matching heritage sites</h2>
          <div className={styles.directory}>
            {items.map(site => {
              const image = coverImage(site);
              return (
                <a key={site.id} href={'/sites/' + site.slug} className={`site-card ${styles.row}`}>
                  {image ? <PublicationImage {...thumbnailProps(image)} alt="" width={272} height={170} sizes="(max-width: 550px) 29vw, (max-width: 950px) 25vw, (max-width: 1360px) 20vw, 272px" /> : <span className={styles.missing}>No photograph</span>}
                  <div>
                    {/* The category is already in the active filter, so it is shown only in mixed lists. */}
                    {!active && <span className="eyebrow">{site.category}</span>}
                    <h3>{site.name}</h3>
                    <span>{site.location}</span>
                  </div>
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
