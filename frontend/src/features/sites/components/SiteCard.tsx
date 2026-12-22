import PublicationImage from '@/components/ui/PublicationImage';
import { mediaThumb } from '@/lib/media';
import type { SiteSummary } from '@/lib/api';
import { coverImage } from '../lib/cover-image';

// showCategory is off where the heading above the cards already names the category.
export default function SiteCard({ site, text, showCategory = true }: { site: SiteSummary; text?: string; showCategory?: boolean }) {
  const cover = coverImage(site);
  // A document navigation keeps filtered results and Back reliable across dynamic site routes.
  return <a href={`/sites/${site.slug}`} className="site-card">
    <div className="card-media">
      {/* A site without any photograph shows a quiet placeholder instead of a broken image. */}
      {cover ? <PublicationImage src={mediaThumb(cover)} unoptimized alt="" fill /> : <span className="image-placeholder">Photograph unavailable</span>}
    </div>
    <div className="card-body">
      <p className="card-kicker">{showCategory && `${site.category} · `}{site.location}</p>
      <h3 className="card-title">{site.name}</h3>
      {text && <p>{text}</p>}
    </div>
  </a>;
}
