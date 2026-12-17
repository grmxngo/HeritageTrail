import Image from 'next/image';
import Link from 'next/link';
import PageHeader from '@/components/ui/PageHeader';
import { fetchAllSites, fetchCategories } from '@/lib/api';
import { imageProps } from '@/lib/media';
import { artDirection } from '@/features/sites/lib/direction';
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
    {!chapters.length && <p>No sites available.</p>}
    {chapters.map(({ title, id, sites }, i) => {
      const lead = sites.find(site => site.images.length) || sites[0];
      const { cover, rest, captions } = artDirection(lead);
      // The second supporting photograph illustrates the architecture chapter.
      const photo = captions.has(rest[1]) ? rest[1] : rest.find(src => captions.has(src)) || cover;
      const detail = photo && captions.get(photo);
      return <section key={id} id={id} className={styles.chapter} aria-labelledby={id + '-title'}>
        {photo && <figure className={`${styles.photo} ${i ? 'chapter-entry' : 'editorial-entry'}`}>
          <Link href={'/sites/' + lead.slug} tabIndex={-1} aria-hidden="true">
            <Image {...imageProps(photo)} alt="" fill
              sizes="(max-width: 800px) 100vw, 50vw" priority={i === 0} />
          </Link>
          <figcaption>{lead.name}{detail && <span> · {detail}</span>}</figcaption>
        </figure>}
        <div className={styles.copy}>
          <h2 id={id + '-title'}>{title}</h2>
          <div className={styles.places}>
            {[lead, ...sites.filter(site => site.id !== lead.id)].map(site => (
              <Link key={site.id} href={'/sites/' + site.slug}>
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
