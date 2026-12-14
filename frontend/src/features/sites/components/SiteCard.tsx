import Image from 'next/image';
import { media } from '@/lib/api';
import type { Site } from '@/lib/api';
import Icon, { categoryIcon } from '@/components/brand/Icon';
import { coverImage } from '../lib/cover-image';

export default function SiteCard({ site }: { site: Site }) {
  const cover = coverImage(site);
  // A document navigation keeps filtered results and Back reliable across dynamic site routes.
  return <a href={`/sites/${site.slug}`} className="site-card">
    <div className="card-media">
      {/* A site without any photograph shows a quiet placeholder instead of a broken image. */}
      {cover ? <Image src={media(cover)} alt={site.name} fill sizes="(max-width: 700px) 100vw, (max-width: 1050px) 50vw, 33vw" unoptimized={/^https?:/.test(cover)} /> : <span className="image-placeholder">Photograph unavailable</span>}
      <span className="card-category"><Icon name={categoryIcon(site.category)} />{site.isAssociated ? `Associated location · ${site.category}` : site.category}</span>
    </div>
    <div className="card-body">
      <p className="card-kicker">{site.location}</p>
      <h3 className="card-title">{site.name}</h3>
    </div>
  </a>;
}
