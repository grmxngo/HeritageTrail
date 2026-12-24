import type { Site } from '@/lib/api/contracts';
import { sitePhotos } from '../lib/site-photos';
import PhotographRow from './PhotographRow';

// Every photograph of the place, whole. Pressing one opens it large.
export default function SitePhotographs({ site }: { site: Site }) {
  const photos = sitePhotos(site).map(({ src, alt }) => ({ id: src, imageUrl: src, caption: alt || site.name }));
  if (!photos.length) return null;
  return (
    <section id="photographs" className="photographs" aria-labelledby="photographs-title">
      <h2 id="photographs-title">Photographs</h2>
      <PhotographRow photos={photos} />
    </section>
  );
}
