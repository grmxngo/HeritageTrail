import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import NextPage from '@/components/stage/NextPage';
import Years from '@/components/stage/Years';
import Stage, { type StagePhoto } from '@/components/stage/Stage';
import { aboutContent, aboutKey, aboutOrder } from '@/features/about/lib/about-content';
import { siteKey, stagePhotos } from '@/features/sites/lib/stage-photos';
import { fetchAllSites, type AboutPage } from '@/lib/api';
import { getCachedAboutPages } from '@/lib/api/server-cache';
import { media } from '@/lib/media';
import { summariseText } from '@/lib/seo';

// The browser tab and social shares show the page's real title and first paragraph.
export async function generateMetadata({ params }: { params: Promise<{ slug: string }> }): Promise<Metadata> {
  const { slug } = await params;
  const pages: AboutPage[] = await getCachedAboutPages().catch(() => []);
  const page = pages.find((item) => item.slug === slug);
  if (!page) return { title: 'About us' };

  const description = summariseText(page.content);
  const canonical = `/about/${page.slug}`;
  // Social networks show photographs, not drawings.
  const illustration = page.heroImage?.endsWith('.svg');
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

const photoOf = (page: AboutPage): StagePhoto | undefined => page.heroImage ? { src: page.heroImage, alt: page.title } : undefined;

// One page of About us: its text, then a line of people, dates or partners, each with the place it belongs to.
export default async function AboutPage({ params }: { params: Promise<{ slug: string }> }) {
  const { slug } = await params;
  const pages = aboutOrder(await getCachedAboutPages());
  const page = pages.find(item => item.slug === slug);
  if (!pages.length && slug === 'what-we-do') {
    return <article><h1>About us</h1><p className="lede">Our story is being updated. Please check back shortly.</p></article>;
  }
  if (!page) notFound();

  // The text is stored with one paragraph per line. Lines with "|" are the rows.
  const { paragraphs: [lead, ...more], cards } = aboutContent(page.content);
  // The page stays readable when the photographs of the places cannot be loaded.
  const sites = cards.some(card => card.site) ? await fetchAllSites().then(result => result.items).catch(() => []) : [];
  const places = sites.filter(site => cards.some(card => card.site === site.slug));
  const own = photoOf(page);
  const photos = Object.assign(own ? { [aboutKey(page.slug)]: own } : {}, ...places.map(site => stagePhotos(site, 1))) as Record<string, StagePhoto>;
  const next = pages[(pages.indexOf(page) + 1) % pages.length];

  return (
    <>
      <Stage photos={photos} cover={<><h1>{page.title}</h1><p><a href="/about">About us</a></p></>}>
        <section className="chapter" aria-label={page.title}>
          {lead && <p className="lead-line">{lead}</p>}
          {more.map((text, at) => <p key={at}>{text}</p>)}
          {cards.length > 0 && <Years ordered={page.slug === 'achievements'} items={cards.map(card => {
            const site = places.find(item => item.slug === card.site);
            const key = site && siteKey(site.slug);
            return {
              title: card.title, label: card.label, photo: key,
              // The photograph beside a row shows this place.
              text: <>{card.text}{site && <> <a href={'/sites/' + site.slug} data-photo={key}>{site.name}</a></>}</>,
            };
          })} />}
        </section>
      </Stage>
      {next !== page && <NextPage href={'/about/' + next.slug} label="About us" name={next.title} photoKey={aboutKey(next.slug)} photo={photoOf(next)} />}
    </>
  );
}
