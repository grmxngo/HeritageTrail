import PublicationImage from '@/components/ui/PublicationImage';
import { mediaThumb } from '@/lib/media';
import type { SiteSummary } from '@/lib/api';
import Icon, { categoryIcon } from '@/components/brand/Icon';
import { coverImage } from '../lib/cover-image';

export default function SiteCard({ site }: { site: SiteSummary }) {
  const cover = coverImage(site);
  // A document navigation keeps filtered results and Back reliable across dynamic site routes.
  return <a href={`/sites/${site.slug}`} className="site-card">
    <div className="card-media">
      {/* A site without any photograph shows a quiet placeholder instead of a broken image. */}
      {cover ? <PublicationImage src={mediaThumb(cover)} unoptimized alt="" fill /> : <span className="image-placeholder">Photograph unavailable</span>}
      <span className="card-category"><Icon name={categoryIcon(site.category)} />{site.isAssociated ? `Associated location · ${site.category}` : site.category}</span>
    </div>
    <div className="card-body">
      <p className="card-kicker">{site.location}</p>
      <h3 className="card-title">{site.name}</h3>
    </div>
  </a>;
}
