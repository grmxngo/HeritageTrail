import Stage from '@/components/stage/Stage';
import { Sections } from '@/components/stage/parts';
import PublicationImage from '@/components/ui/PublicationImage';
import { coverImage } from '@/features/sites/lib/cover-image';
import { siteKey, stagePhotos } from '@/features/sites/lib/stage-photos';
import { fetchAllSites, fetchCategories } from '@/lib/api';
import { thumbnailProps } from '@/lib/media';

export const metadata = {
  title: 'Explore',
  description: 'Forts, palaces, temples, monuments and museums around the world, grouped by type.',
  alternates: { canonical: '/explore' },
};
export const dynamic = 'force-dynamic';

// Explore (/explore): every place as one line, by type. Finding a place by name is the work of Heritage Sites.
export default async function ExplorePage() {
  const [{ items }, categories] = await Promise.all([fetchAllSites(), fetchCategories()]);
  // A place marked as "other heritage location" appears once, in the last group, with its own photograph.
  const groups = [
    ...categories.map(({ id, name }) => ({
      id: 'kind-' + id, title: name, short: name, thumbs: false,
      sites: items.filter(site => !site.isAssociated && site.category === name),
    })),
    { id: 'associated', title: 'Other heritage locations', short: 'Other heritage locations', thumbs: true, sites: items.filter(site => site.isAssociated) },
  ].filter(group => group.sites.length);
  const photos = Object.assign({}, ...groups.flatMap(group => group.sites.map(site => stagePhotos(site, 1))));

  return (
    <Stage photos={photos} open>
      <h1>Explore</h1>
      {!items.length && <p>No sites available.</p>}
      <Sections label="Types of place" items={groups.map(({ id, short }) => ({ id, name: short }))} />
      {groups.map(({ id, title, thumbs, sites }) => (
        <section key={id} id={id} className="place-list" aria-labelledby={id + '-title'}>
          <h2 id={id + '-title'}>{title}</h2>
          {sites.map(site => {
            const cover = coverImage(site);
            return (
              <a key={site.id} href={'/sites/' + site.slug} data-step="" data-photo={siteKey(site.slug)}>
                {thumbs && cover && <span className="thumb"><PublicationImage {...thumbnailProps(cover)} alt="" fill sizes="104px" /></span>}
                <span className="name">{site.name}</span>
                <small>{site.location}</small>
              </a>
            );
          })}
        </section>
      ))}
    </Stage>
  );
}
