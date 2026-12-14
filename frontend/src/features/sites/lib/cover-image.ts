// Which photograph of a site is the cover and which illustrates the architecture chapter.
// The art direction may name them per site in photography.json; such a choice only counts while that photograph
// is still among the site's images, so a change made in the admin console is always respected.

import type { Site } from '@/lib/api';
import photography from '../photography.json';

export function coverImage(site: Pick<Site, 'slug' | 'images'>): string | undefined {
  const preferred = (photography.covers as Record<string, string>)[site.slug];
  return preferred && site.images.includes(preferred) ? preferred : site.images[0];
}

export function architectureImage(site: Pick<Site, 'slug' | 'images'>): string | undefined {
  const preferred = (photography.architecture as Record<string, string>)[site.slug];
  return preferred && site.images.includes(preferred)
    ? preferred
    : site.images.find(image => image !== coverImage(site));
}
