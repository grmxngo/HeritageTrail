import Link from 'next/link';
import { getCachedAboutPages } from '@/lib/api/server-cache';
import AboutImage from '@/features/about/components/AboutImage';
import styles from './page.module.css';

export const metadata = { title: 'About us', alternates: { canonical: '/about' } };
export const dynamic = 'force-dynamic';

// About us (/about): shows every About page as a chapter. Staff edit the text in the admin area.
export default async function About() {
  const pages = await getCachedAboutPages();
  // These two introduce the organisation, so they come first. The others keep the order set by the API.
  const opening = ['what-we-do', 'read-about-us'];
  const chapters = [
    ...opening.flatMap(slug => pages.filter(page => page.slug === slug)),
    ...pages.filter(page => !opening.includes(page.slug)),
  ];

  return (
    <article className={styles.story}>
      <h1>About us</h1>
      {!chapters.length && <p>Our story is being updated. Please check back shortly.</p>}
      {chapters.map((page, index) => (
        <section className={styles.chapter} key={page.slug}>
          <div>
            <h2><Link prefetch={false} href={'/about/' + page.slug}>{page.title}</Link></h2>
            {/* Each line typed in the admin form becomes a paragraph. */}
            {page.content.split('\n').map(line => line.trim()).filter(Boolean).map((line, i) =>
              <p key={i}>{line}</p>)}
          </div>
          <AboutImage src={page.heroImage} priority={index === 0} />
        </section>
      ))}
    </article>
  );
}
