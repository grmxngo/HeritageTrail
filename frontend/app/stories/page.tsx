import Image from 'next/image';
import { fetchStories } from '@/lib/api';
import { imageProps } from '@/lib/media';
import PageHeader from '@/components/ui/PageHeader';
import styles from './stories.module.css';

export const dynamic = 'force-dynamic';
export const metadata = { title: 'Stories', alternates: { canonical: '/stories' } };

export default async function Stories() {
  const stories = await fetchStories();
  return <>
    <PageHeader title="Stories" />
    <div className={styles.collection}>
      {stories.length === 0 && <p>No stories have been published yet.</p>}
      {stories.map(s => <a key={s.id} href={'/stories/' + s.id} className={styles.card}>
        {s.cover && <Image {...imageProps(s.cover)} width={840} height={500} alt="" />}
        <span>{s.eventSlug ? 'Field report' : 'Essay'} · {s.siteName || 'Looking closer'}</span>
        <h2>{s.title}</h2>
        <p>{s.intro}</p>
        <strong>Read story →</strong>
      </a>)}
    </div>
  </>;
}
