import { fetchGallery } from '@/lib/api';

export default async function RelatedPhotographs({ kind, id }: { kind: 'event' | 'site'; id: string }) {
  // The main profile should remain readable if the supplementary gallery is unavailable.
  const photos = await fetchGallery().catch(() => []);
  const related = photos.filter(photo => photo.refType === kind && photo.refId === id);
  if (!related.length) return null;

  return (
    <section aria-label="Related photographs">
      {related.map(photo => (
        <p key={photo.id}>
          <a className="text-link" href={'/gallery?kind=' + kind + '&photo=' + encodeURIComponent(photo.id)}>
            {related.length === 1 ? 'View in gallery' : photo.caption} →
          </a>
        </p>
      ))}
    </section>
  );
}
