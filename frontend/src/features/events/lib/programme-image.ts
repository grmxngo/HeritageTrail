import type { EventItem, Site } from '@/lib/api/contracts';
import { coverImage } from '@/features/sites/lib/cover-image';

// An event's own poster takes priority over the current site card photograph.
export function programmeImage(event: Pick<EventItem, 'posterUrl' | 'siteId'>, sites: Pick<Site, 'id' | 'slug' | 'images'>[]) {
  if (event.posterUrl) return event.posterUrl;
  const site = sites.find(item => item.id === event.siteId);
  return site && coverImage(site);
}
