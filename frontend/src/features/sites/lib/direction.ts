import type { Site } from '@/lib/api/contracts';
import { coverImage } from './cover-image';
import { directions, fallback } from '../story-art';

export function artDirection(site: Site) {
  const art = Object.hasOwn(directions, site.slug) ? directions[site.slug] : fallback;
  const captions = new Map(art.photos.map(([i, alt]) => [`/images/sites/${site.slug}/img${i}.jpg`, alt]));
  const preferred = Array.from(captions.keys());
  const available = preferred.filter(src => site.images.includes(src));
  const original = !!preferred[0] && site.images.includes(preferred[0]);
  const cover = original ? preferred[0] : coverImage(site);
  const rest = [...new Set([...available, ...site.images])].filter(src => src !== cover);
  return { art, cover, rest, captions, original };
}
