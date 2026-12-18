// One "About us" page: /about/{slug}. The six pages and their names come from the brief (What we do, Our mission,
// Our team, Our achievements, Our supporters, Read About us); the admin edits the title and text of each.
import styles from './page.module.css';
import type { Metadata } from 'next';
import AboutImage, { isIllustration } from '@/features/about/components/AboutImage';
import { media } from '@/lib/media';
import { getCachedAboutPages } from '@/lib/api/server-cache';
import type { AboutPage } from '@/lib/api';
import { notFound } from 'next/navigation';
import Lead from '@/components/ui/Lead';
import { summariseText } from '@/lib/seo';


// The browser tab and social shares show the page's real title and first paragraph.
export async function generateMetadata({ params }: { params: Promise<{ slug: string }> }): Promise<Metadata> {
  const { slug } = await params;
  const pages: AboutPage[] = await getCachedAboutPages().catch(() => []);
  const page = pages.find((item) => item.slug === slug);
  if (!page) return { title: 'About us' };

  const description = summariseText(page.content);
  const canonical = `/about/${page.slug}`;
  const illustration = isIllustration(page.heroImage);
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

  // 1. All pages are read once per request via React cache and used for both the article and its sidebar.
  const pages: AboutPage[] = await getCachedAboutPages();
  const page = pages.find((item) => item.slug === slug);
  if (!pages.length && slug === 'what-we-do') {
    return <article><h1>About us</h1><p className="lede">Our story is being updated. Please check back shortly.</p></article>;
  }
  if (!page) notFound();

  // 2. The text is stored with one paragraph per line; an empty first paragraph is dropped.
  const paragraphs = page.content.split('\n').map((line: string) => line.trim()).filter(Boolean);

  return (
    <article>
      <h1>{page.title}</h1>

      <AboutImage src={page.heroImage} priority />

      {/* The first paragraph is larger, as an introduction. */}
      {paragraphs[0] && <Lead>{paragraphs[0]}</Lead>}

      {paragraphs.slice(1).map((text: string, at: number) => (
        <p key={at} className={styles.paragraph}>{text}</p>
      ))}
    </article>
  );
}
