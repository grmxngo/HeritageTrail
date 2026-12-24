import PublicationImage from '@/components/ui/PublicationImage';
import { aboutContent, aboutKey, aboutOrder } from '@/features/about/lib/about-content';
import styles from '@/features/about/components/AboutIndex.module.css';
import { getCachedAboutPages } from '@/lib/api/server-cache';
import { coverSizes, imageProps } from '@/lib/media';

export const metadata = { title: 'About us', alternates: { canonical: '/about' } };
export const dynamic = 'force-dynamic';

// About us (/about): the first About page opens it, the others follow with one sentence each, then Contact us.
// Staff edit the pages in the admin area.
export default async function About() {
  const [first, ...others] = aboutOrder(await getCachedAboutPages());

  return (
    <>
      <header className="page-header"><h1>About us</h1></header>
      {first ? (
        <a href={'/about/' + first.slug} className={styles.first} data-photo={aboutKey(first.slug)}>
          {first.heroImage && (
            <span className="carry zoom"><PublicationImage {...imageProps(first.heroImage)} alt="" fill priority sizes={coverSizes} /></span>
          )}
          <span className="name">{first.title}</span>
          <span className={styles.sentence}>{aboutContent(first.content).paragraphs[0]}</span>
        </a>
      ) : <p>Our story is being updated. Please check back shortly.</p>}
      <div className={styles.others}>
        {others.map(page => (
          <a key={page.slug} href={'/about/' + page.slug}>
            <span className="name">{page.title}</span>
            <span>{aboutContent(page.content).paragraphs[0]}</span>
          </a>
        ))}
        <a href="/contact">
          <span className="name">Contact us</span>
          <span>Send a message, or find our address and phone number.</span>
        </a>
      </div>
    </>
  );
}
