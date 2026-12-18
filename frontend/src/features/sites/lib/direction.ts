import type { Site } from '@/lib/api/contracts';
import { coverImage } from './cover-image';
import stories from '../story-art.json';

type Direction = {
  ink: string;
  paper: string;
  focus: string;
  mobile?: string;
  // Seed photograph numbers in reading order. Replacements retain their API order.
  photos: { index: number; alt: string }[];
  titles: string[];
  mark?: string;
};

// Each mark is drawn on a 72-unit square centred on the seal.
const directions: Record<string, Direction> = stories;
const fallback: Direction = {
  ink: '#273b30', paper: '#f6f0e4',
  focus: '50% 50%', photos: [], titles: ['History', 'Architecture', 'Culture'],
};

export function artDirection(site: Site) {
  const art = Object.hasOwn(directions, site.slug) ? directions[site.slug] : fallback;
  const captions = new Map(art.photos.map(({ index, alt }) => [`/images/sites/${site.slug}/img${index}.jpg`, alt]));
  const preferred = Array.from(captions.keys());
  const available = preferred.filter(src => site.images.includes(src));
  const original = !!preferred[0] && site.images.includes(preferred[0]);
  const cover = original ? preferred[0] : coverImage(site);
  const rest = [...new Set([...available, ...site.images])].filter(src => src !== cover);
  return { art, cover, rest, captions, original };
}
