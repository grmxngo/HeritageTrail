import Image from 'next/image';
import { notFound } from 'next/navigation';
import { cache } from 'react';
import { fetchStory } from '@/lib/api';
import { ApiError } from '@/lib/api/http';
import { imageProps } from '@/lib/media';
import styles from '../stories.module.css';

export const dynamic = 'force-dynamic';
type Props = { params: Promise<{ id: string }> };
const read = cache(async (id: string) => {
  try { return await fetchStory(id); }
  catch (err) {
    if (err instanceof ApiError && err.status === 404) notFound();
    throw err;
  }
});
export async function generateMetadata({ params }: Props) {
  const s = await read((await params).id);
  return { title: s.title, description: s.intro, alternates: { canonical: '/stories/' + s.id } };
}

export default async function StoryPage({ params }: Props) {
  const s = await read((await params).id);
  return <article className={styles.story}>
    <a className="text-link" href="/stories">← All stories</a>
    <h1>{s.title}</h1>
    <p className={styles.intro}>{s.intro}</p>
    <small>{s.author} · <time dateTime={s.publishedAt}>{new Date(s.publishedAt).toLocaleDateString('en-GB', { dateStyle: 'long', timeZone: 'UTC' })}</time></small>
    {s.cover && <Image {...imageProps(s.cover)} width={1200} height={740} alt={s.siteName || ''} />}
    {s.body.split(/\n\s*\n/).map((para, i) => <p key={i}>{para}</p>)}
    <nav aria-label="Explore further">
      {s.eventSlug && <a className="text-link" href={'/events/' + s.eventSlug}>Programme · {s.eventTitle} →</a>}
      {s.siteSlug && <a className="text-link" href={'/sites/' + s.siteSlug}>Explore {s.siteName} →</a>}
      {!s.siteSlug && <a className="text-link" href="/sites">Explore heritage sites →</a>}
    </nav>
  </article>;
}
