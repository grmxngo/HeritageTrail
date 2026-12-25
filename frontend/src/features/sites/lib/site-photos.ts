import type { Site } from '@/lib/api/contracts';
import { coverImage } from './cover-image';
import catalogue from '../catalogue-photos.json';

export type SitePhoto = { src: string; alt?: string; focus?: string; mobile?: string; contain?: boolean; small?: boolean };
type CataloguePhoto = Omit<SitePhoto, 'src'> & { index: number };
const originals = new Map<string, CataloguePhoto[]>(Object.entries(catalogue));

// The saved site owns membership and cover choice. Metadata never restores a removed file.
export function sitePhotos(site: Pick<Site, 'slug' | 'images' | 'coverImage' | 'photoNotes'>): SitePhoto[] {
  const cover = coverImage(site);
  if (!cover) return [];

  const photos = new Map<string, SitePhoto>();
  for (const { index, ...details } of originals.get(site.slug) ?? []) {
    const src = '/images/sites/' + site.slug + '/img' + index + '.jpg';
    if (site.images.includes(src)) photos.set(src, { src, ...details });
  }

  // Keep catalogue reading order, then append staff uploads in their saved order.
  for (const src of site.images) {
    const note = site.photoNotes?.find(item => item.url === src);
    if (note) {
      photos.set(src, { src, alt: note.description, focus: note.focusX + '% ' + note.focusY + '%' });
    } else if (!photos.has(src)) {
      photos.set(src, { src });
    }
  }
  const first = photos.get(cover)!;
  photos.delete(cover);
  return [first, ...photos.values()];
}
