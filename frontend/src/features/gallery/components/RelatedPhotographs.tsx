import { fetchRelatedPhotographs } from '@/lib/api';

export default async function RelatedPhotographs({ kind, id }: { kind: 'event' | 'site'; id: string }) {
  // The main profile should remain readable if the supplementary gallery is unavailable.
  const related = await fetchRelatedPhotographs(kind, id).catch(() => []);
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
