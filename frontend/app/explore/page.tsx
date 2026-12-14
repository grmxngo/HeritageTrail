// Explore page: every heritage site grouped under its category, followed by the associated heritage locations.
// This is the brief's "Heritage Sites: the list or other category … Forts, Palaces, Museums, Temples, Monuments"
// and "Other Heritage Locations … associated with the organisation" in one overview.

import styles from './page.module.css';
import { fetchSites, fetchCategories } from '@/lib/api';
import SiteCard from '@/features/sites/components/SiteCard';
import PageHeader from '@/components/ui/PageHeader';
import Link from 'next/link';

export const metadata = {
  title: 'Explore',
  description: 'Explore world heritage sites grouped by architectural kind alongside associated heritage locations.',
  alternates: { canonical: '/explore' },
};

export const dynamic = 'force-dynamic';

export default async function ExplorePage() {
  // Three requests sent together: all sites, the categories, and the associated locations only.
  const [{ items: sites }, categories, associated] = await Promise.all([
    fetchSites('pageSize=50'),
    fetchCategories(),
    fetchSites('associated=true&pageSize=50'),
  ]);

  return (
    <div>
      <PageHeader eyebrow="Explore · Worldwide" title="Explore heritage" lede="The sites grouped by what they are." />
      {/* One section per category (excluding associated locations shown in their own section below). */}
      {categories.map(cat => {
        const inCategory = sites.filter(s => s.category === cat.name && !s.isAssociated);
        if (inCategory.length === 0) return null;
        return (
          <section key={cat.id}>
            <div className="section-head">
              <h2>{cat.name}</h2>
              <Link href={`/sites?category=${encodeURIComponent(cat.name)}`} className={styles.categoryLink}>Filter these sites →</Link>
            </div>
            <div className="cards">
              {inCategory.map(site => <SiteCard key={site.id} site={site} />)}
            </div>
          </section>
        );
      })}
      {/* The locations associated with the organisation, with their images. */}
      <section>
        <div className="section-head">
          <h2>Other heritage locations</h2>
          <Link href="/sites?associated=true" className={styles.categoryLink}>All associated locations →</Link>
        </div>
        {associated.items.length === 0 ? (
          <p className="empty-state">No associated locations have been added yet.</p>
        ) : (
          <div className="cards">
            {associated.items.map(site => <SiteCard key={site.id} site={site} />)}
          </div>
        )}
      </section>
    </div>
  );
}
