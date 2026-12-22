import PublicationImage from '@/components/ui/PublicationImage';
import Link from 'next/link';
import PageHeader from '@/components/ui/PageHeader';
import { fetchAllSites, fetchCategories } from '@/lib/api';
import { imageProps } from '@/lib/media';
import { sitePhotos } from '@/features/sites/lib/site-photos';
import styles from './page.module.css';

export const metadata = {
  title: 'Explore',
  description: 'A field guide to architectural forms and the places connected with HeritageTrail.',
  alternates: { canonical: '/explore' },
};
export const dynamic = 'force-dynamic';

export default async function ExplorePage() {
  const [{ items }, categories] = await Promise.all([fetchAllSites(), fetchCategories()]);
  // A location associated with the organisation appears once, in its own chapter.
  const chapters = categories.map(category => ({
    title: category.name, id: 'kind-' + category.id,
    sites: items.filter(site => !site.isAssociated && site.category === category.name),
  })).filter(chapter => chapter.sites.length);
  const associated = items.filter(site => site.isAssociated);
  if (associated.length) chapters.push({
    title: 'Other heritage locations', id: 'associated', sites: associated,
  });

  return <div>
    <PageHeader title="Explore" />
    <p className="lede">Browse by type of place, or <Link href="/sites">search by name or country</Link>.</p>
    {!chapters.length && <p>No sites available.</p>}
    {chapters.map(({ title, id, sites }, i) => {
      const lead = sites.find(site => site.images.length) || sites[0];
      // Prefer the architecture photograph and fall back to any remaining view.
      const [cover, history, architecture] = sitePhotos(lead);
      const photo = architecture ?? history ?? cover;
      return <section key={id} id={id} className={styles.chapter} aria-labelledby={id + '-title'}>
        {photo && <figure className={styles.photo}>
          <Link prefetch={false} href={'/sites/' + lead.slug} tabIndex={-1} aria-hidden="true">
            <PublicationImage {...imageProps(photo.src)} alt="" fill
              sizes="(max-width: 800px) 100vw, 50vw" priority={i === 0} />
          </Link>
          <figcaption>{lead.name}{photo.alt && <span> · {photo.alt}</span>}</figcaption>
        </figure>}
        <div className={styles.copy}>
          <h2 id={id + '-title'}>{title}</h2>
          <div className={styles.places}>
            {[lead, ...sites.filter(site => site.id !== lead.id)].map(site => (
              <Link prefetch={false} key={site.id} href={'/sites/' + site.slug}>
                <span>{site.name}<small>{site.isAssociated && site.category + ' · '}{site.location}</small></span>
                <span aria-hidden="true">↗</span>
              </Link>
            ))}
          </div>
        </div>
      </section>;
    })}
  </div>;
}
