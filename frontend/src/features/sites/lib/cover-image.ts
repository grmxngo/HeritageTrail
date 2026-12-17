// Card photography stays independent of the full-screen story crop.
import type { Site } from '@/lib/api';
import photography from '../photography.json';

export function coverImage(site: Pick<Site, 'slug' | 'images'>): string | undefined {
  const preferred = (photography.covers as Record<string, string>)[site.slug];
  return preferred && site.images.includes(preferred) ? preferred : site.images[0];
}
