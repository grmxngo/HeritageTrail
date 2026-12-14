// Gallery page: /gallery. The images are added by the admin ("Adding Gallery section: images of different
// heritage sites and programmes conducted must be added by the admin").
import { fetchGallery } from '@/lib/api';
import PageHeader from '@/components/ui/PageHeader';
import GalleryCollection from '@/features/gallery/components/GalleryCollection';

export const dynamic = 'force-dynamic';
export const metadata = {
  title: 'Gallery',
  description: 'Curated photographs of heritage sites and field programmes across five continents.',
  alternates: { canonical: '/gallery' },
};

export default async function GalleryPage() {
  const items = await fetchGallery();
  return (
    <div>
      <PageHeader eyebrow="Gallery" title="Heritage in photographs" lede="Open a photograph to see the details." />
      {items.length
        ? <GalleryCollection items={items} />
        : <p className="empty-state">Photographs will appear here when added by our team.</p>}
    </div>
  );
}
