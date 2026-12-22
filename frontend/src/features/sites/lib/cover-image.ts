import type { Site } from '@/lib/api';

// The editor owns this selection. Older records can still use their first photograph.
export function coverImage(site: Pick<Site, 'coverImage' | 'images'>): string | undefined {
  const selected = site.coverImage;
  return selected && site.images.includes(selected) ? selected : site.images[0];
}
