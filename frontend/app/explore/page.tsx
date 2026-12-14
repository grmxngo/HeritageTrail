import Link from 'next/link';
import PageHeader from '@/components/ui/PageHeader';
import { fetchAllSites, fetchCategories, media, mediaThumb } from '@/lib/api';
import { coverImage, architectureImage } from '@/features/sites/lib/cover-image';
import styles from './page.module.css';

export const metadata = {
  title: 'Explore',
  description: 'A field guide to architectural forms and the places connected with HeritageTrail.',
  alternates: { canonical: '/explore' },
};
export const dynamic = 'force-dynamic';

const questions: Record<string, string> = {
  Forts: 'How did the landscape shape the walls?',
  Palaces: 'Where does a courtyard turn into a room?',
  Temples: 'How does an entrance frame a sacred place?',
  Monuments: 'Whose memory does the stone carry?',
  Museums: 'What can a building tell us about its collection?',
};

export default async function ExplorePage() {
  const [{ items }, categories] = await Promise.all([fetchAllSites(), fetchCategories()]);
  // A location associated with the organisation appears once, in its own chapter.
  const chapters = categories.map(category => ({
    title: category.name, id: 'kind-' + category.id,
    sites: items.filter(site => !site.isAssociated && site.category === category.name),
    href: '/sites?category=' + encodeURIComponent(category.name),
  })).filter(chapter => chapter.sites.length);
  const associated = items.filter(site => site.isAssociated);
  if (associated.length) chapters.push({
    title: 'Other heritage locations', id: 'associated', sites: associated, href: '/sites?associated=true',
  });

  return <div>
    <PageHeader eyebrow="Field guide" title="Explore heritage" lede="Look for the details that connect places across continents." />
    {chapters.length ? <nav className={styles.index} aria-label="Chapters">
      {chapters.map((c, i) => <a href={'#' + c.id} key={c.id}><small>{String(i + 1).padStart(2, '0')}</small> {c.title}</a>)}
    </nav> : <p>New chapters will appear as places are added.</p>}
    {chapters.map(({ title, id, sites, href }, i) => {
      const lead = sites.find(site => site.images.length) || sites[0];
      const cover = coverImage(lead);
      const detail = architectureImage(lead);
      return <section key={id} id={id} className={styles.chapter} aria-labelledby={id + '-title'}>
        {cover && <Link href={'/sites/' + lead.slug} className={styles.photo} data-reveal>
          <img src={media(cover)} alt={lead.name} loading={i ? 'lazy' : 'eager'} />
          {detail && detail !== cover && <img src={mediaThumb(detail)} alt="" loading="lazy" />}
        </Link>}
        <div className={styles.copy}>
          <p className="eyebrow">Chapter {String(i + 1).padStart(2, '0')} / {title}</p>
          <h2 id={id + '-title'}>{questions[title] || (id === 'associated' ? 'Where else does the trail lead?' : title)}</h2>
          <p className={styles.text}>{lead.architectureSignificance || lead.historicalBackground}</p>
          <div className={styles.places}>
            {[lead, ...sites.filter(site => site.id !== lead.id)].map(site => {
              const img = coverImage(site);
              return <Link key={site.id} href={'/sites/' + site.slug}>
                {img && <img src={mediaThumb(img)} alt="" loading="lazy" />}
                <span>{site.name}<small>{site.isAssociated && site.category + ' · '}{site.location}</small></span><span aria-hidden="true">↗</span>
              </Link>;
            })}
          </div>
          <Link href={href} className="text-link">Browse {id === 'associated' ? 'associated locations' : title.toLowerCase()} →</Link>
        </div>
      </section>;
    })}
  </div>;
}
