import type { EventItem } from '@/lib/api/contracts';
import { sitePhotos } from '@/features/sites/lib/site-photos';

// Editorial order for the catalogue walks. These are views of the site, not evidence of attendance.
const views: Record<string, number[]> = {
  'temple-walk-angkor': [4, 2, 3, 0],
  'sunrise-walk-machu-picchu': [3, 0, 2, 1],
  'stonehenge-landscape-walk': [3, 0, 2, 1],
  'giza-plateau-walk': [0, 1, 3, 2],
};

export function routePhotos({ site, slug }: EventItem) {
  if (!site?.images?.length) return [];
  const photos = sitePhotos({ slug: site.slug, images: site.images });
  const order = Object.hasOwn(views, slug) ? views[slug] : [];
  const preferred = order.map(index => '/images/sites/' + site.slug + '/img' + index + '.jpg');
  const rank = (src: string) => preferred.includes(src) ? preferred.indexOf(src) : preferred.length;
  return photos.sort((a, b) => rank(a.src) - rank(b.src));
}
