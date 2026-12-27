import { fetchStories } from '@/lib/api';

export default async function RelatedStories({ site, event }: { site?: string; event?: string }) {
  const stories = await fetchStories(event ? { event } : { site }).catch(() => []);
  const matched = stories.filter(s => event ? s.eventSlug === event : s.siteSlug === site);
  if (!matched.length) return null;
  return <section className="chapter" aria-label="Related stories">
    <h2>{event ? 'Field report' : 'Stories'}</h2>
    {matched.map(s => <p key={s.id}><a href={'/stories/' + s.id} className="text-link">{s.title} →</a></p>)}
  </section>;
}
