import PublicationImage from '@/components/ui/PublicationImage';
import { mediaThumb } from '@/lib/media';
import type { SiteSummary } from '@/lib/api';
import { coverImage } from '../lib/cover-image';
import { siteKey } from '../lib/stage-photos';

// A place as a photograph, its name and where it is. The photograph opens into the guide.
export default function SiteCard({ site }: { site: SiteSummary }) {
  const cover = coverImage(site);
  return (
    <a href={'/sites/' + site.slug} className="site-card" data-photo={siteKey(site.slug)}>
      <span className="carry zoom">
        {/* A site without any photograph shows a quiet placeholder instead of a broken image. */}
        {cover ? <PublicationImage src={mediaThumb(cover)} unoptimized alt="" fill /> : <span className="image-placeholder">Photograph unavailable</span>}
      </span>
      <span className="name">{site.name}</span>
      <small>{site.location}</small>
    </a>
  );
}
