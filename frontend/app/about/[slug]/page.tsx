// One "About us" page: /about/{slug}. The six pages and their names come from the brief (What we do, Our mission,
// Our team, Our achievements, Our supporters, Read About us); the admin edits the title and text of each.
import styles from './page.module.css';
import type { Metadata } from 'next';
import Image from 'next/image';
import { media } from '@/lib/api';
import { getCachedAboutPages } from '@/lib/api/server-cache';
import type { AboutPage } from '@/lib/api';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import Lead from '@/components/ui/Lead';
import { summariseText } from '@/lib/seo';
import illustrations from '@/features/about/illustrations.json';

// The browser tab and social shares show the page's real title and first paragraph.
export async function generateMetadata({ params }: { params: Promise<{ slug: string }> }): Promise<Metadata> {
  const { slug } = await params;
  const pages: AboutPage[] = await getCachedAboutPages().catch(() => []);
  const page = pages.find((item) => item.slug === slug);
  if (!page) return { title: 'About us' };

  const description = summariseText(page.content);
  const canonical = `/about/${page.slug}`;
  const illustration = (illustrations as Record<string, string>)[page.heroImage || ''];
  const ogImage = !illustration && page.heroImage ? media(page.heroImage) : undefined;
  return {
    title: page.title,
    description,
    alternates: { canonical },
    openGraph: {
      title: `${page.title} | HeritageTrail`,
      description,
      type: 'article',
      url: canonical,
      ...(ogImage ? { images: [{ url: ogImage, alt: page.title }] } : {}),
    },
  };
}

export const dynamic = 'force-dynamic';

export default async function AboutPage({ params }: { params: Promise<{ slug: string }> }) {
  const { slug } = await params;

  // 1. All pages are read once per request via React cache and used for both the article and the next link.
  const pages: AboutPage[] = await getCachedAboutPages();
  const page = pages.find((item) => item.slug === slug);
  if (!pages.length && slug === 'what-we-do') {
    return <article><h1>About us</h1><p className="lede">Our story is being updated. Please check back shortly.</p></article>;
  }
  if (!page) notFound();

  // 2. The text is stored with one paragraph per line; an empty first paragraph is dropped.
  const paragraphs = page.content.split('\n').map((line: string) => line.trim()).filter(Boolean);

  // 3. Picture: one of the brand's own drawings when the page has one (illustrations.json), otherwise the
  //    photograph set for the page in the admin console.
  const illustration = (illustrations as Record<string, string>)[page.heroImage || ''];

  // 4. Previous and next page, for the links under the text.
  const index = pages.findIndex((item) => item.slug === slug);
  const previous = index > 0 ? pages[index - 1] : null;
  const next = index < pages.length - 1 ? pages[index + 1] : null;

  return (
    <article>
      <p className="eyebrow">Organisation</p>
      <h1 className={styles.title}>{page.title}</h1>

      {illustration ? (
        <div className={styles.illustration} aria-hidden="true">
          <img src={illustration} alt="" width="1200" height="500" />
        </div>
      ) : page.heroImage ? (
        <figure className={styles.hero}>
          <Image src={media(page.heroImage)} alt={page.title} width={1600} height={686} sizes="100vw" unoptimized={/^https?:/.test(page.heroImage)} />
        </figure>
      ) : null}

      {/* The first paragraph is larger, as an introduction. */}
      {paragraphs[0] && <Lead>{paragraphs[0]}</Lead>}

      {paragraphs.slice(1).map((text: string, at: number) => (
        <p key={at} className={styles.paragraph}>{text}</p>
      ))}

      <nav className={styles.relatedPages} aria-label="About us pages">
        {next ? (
          <Link href={`/about/${next.slug}`} className={styles.relatedLink}>
            <span className={styles.relatedLabel}>Keep reading</span>
            <span className={styles.relatedTitle}>{next.title} →</span>
          </Link>
        ) : previous ? (
          <Link href={`/about/${previous.slug}`} className={styles.relatedLink}>
            <span className={styles.relatedLabel}>Back to</span>
            <span className={styles.relatedTitle}>← {previous.title}</span>
          </Link>
        ) : null}
      </nav>
    </article>
  );
}
