import type { Site } from '@/lib/api/contracts';
import type { StagePhoto } from '@/components/stage/Stage';
import { sitePhotos } from './site-photos';

/** The key of a site's photograph, the same on every page. 0 is the cover. */
export const siteKey = (slug: string, index = 0) => slug + ':' + index;

/** The photographs of one site for a stage, at most "count" of them. */
export function stagePhotos(site: Pick<Site, 'slug' | 'name' | 'location' | 'images' | 'coverImage' | 'photoNotes'>, count = Infinity) {
  return Object.fromEntries(sitePhotos(site).slice(0, count).map(({ src, alt, focus }, at): [string, StagePhoto] =>
    [siteKey(site.slug, at), { src, focus, alt: alt ?? site.name + ', ' + site.location }]));
}
