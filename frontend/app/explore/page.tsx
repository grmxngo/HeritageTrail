import PublicationImage from '@/components/ui/PublicationImage';
import Link from 'next/link';
import PageHeader from '@/components/ui/PageHeader';
import { fetchAllSites, fetchCategories } from '@/lib/api';
import { imageProps } from '@/lib/media';
import { sitePhotos } from '@/features/sites/lib/site-photos';
import { OTHER_LOCATIONS_NOTE } from '@/features/sites/lib/other-locations';
import styles from './page.module.css';

export const metadata = {
  title: 'Explore',
  description: 'Forts, palaces, temples, monuments and museums around the world, grouped by type.',
  alternates: { canonical: '/explore' },
};
export const dynamic = 'force-dynamic';

export default async function ExplorePage() {
  const [{ items }, categories] = await Promise.all([fetchAllSites(), fetchCategories()]);
  // One chapter for each category. A place marked as "other heritage location" appears once, in its own chapter.
  const chapters = categories.map(category => ({
    title: category.name, id: 'kind-' + category.id, note: '',
    sites: items.filter(site => !site.isAssociated && site.category === category.name),
  })).filter(chapter => chapter.sites.length);
  const associated = items.filter(site => site.isAssociated);
  if (associated.length) chapters.push({
    title: 'Other heritage locations', id: 'associated', note: OTHER_LOCATIONS_NOTE, sites: associated,
  });

  return <div>
    <PageHeader title="Explore" />
    <p className="lede">Browse by type of place, or <Link href="/sites">search by name or country</Link>.</p>
    {!chapters.length && <p>No sites available.</p>}
    {chapters.map(({ title, id, note, sites }, i) => {
      const lead = sites.find(site => site.images.length) || sites[0];
      // A long list gets a second photograph, so the column beside it is not left empty.
      const pictured = sites.length > 8 ? [lead, sites[Math.floor(sites.length / 2)]] : [lead];
      const photos = pictured.flatMap(site => {
        // Prefer the architecture photograph and fall back to any remaining view.
        const [cover, history, architecture] = sitePhotos(site);
        const photo = architecture ?? history ?? cover;
        return photo ? [{ site, photo }] : [];
      });
      return <section key={id} id={id} className={styles.chapter} aria-labelledby={id + '-title'}>
        {photos.length > 0 && <div className={styles.photos}>
          {photos.map(({ site, photo }, at) => <figure key={site.id} className={styles.photo}>
            <Link prefetch={false} href={'/sites/' + site.slug} tabIndex={-1} aria-hidden="true">
              <PublicationImage {...imageProps(photo.src)} alt="" fill
                sizes="(max-width: 800px) 100vw, 50vw" priority={i === 0 && at === 0} />
            </Link>
            <figcaption>{site.name}{photo.alt && <span> · {photo.alt}</span>}</figcaption>
          </figure>)}
        </div>}
        <div className={styles.copy}>
          <h2 id={id + '-title'}>{title}</h2>
          {note && <p>{note}</p>}
          <div className={styles.places}>
            {[lead, ...sites.filter(site => site.id !== lead.id)].map(site => (
              <Link prefetch={false} key={site.id} href={'/sites/' + site.slug}>
                <span>{site.name}<small>{site.isAssociated && site.category + ' · '}{site.location}</small></span>
              </Link>
            ))}
          </div>
        </div>
      </section>;
    })}
  </div>;
}
