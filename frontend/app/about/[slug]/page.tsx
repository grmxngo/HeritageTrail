import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import NextPage from '@/components/stage/NextPage';
import Sections from '@/components/stage/Sections';
import Stage, { type StagePhoto } from '@/components/stage/Stage';
import { Chapters, Columns, Groups, People, Rows, TextPart } from '@/features/about/components/AboutParts';
import { aboutContent, aboutKey, aboutOrder } from '@/features/about/lib/about-content';
import { stagePhotos } from '@/features/sites/lib/stage-photos';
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

// How the sections of a page are laid out. A page that is not listed reads as one column beside its photographs.
const layouts: Partial<Record<string, typeof Rows>> = { mission: Rows, team: People, supporters: Groups };

// Their rows are years or steps, so the order means something.
const inOrder = ['achievements', 'read-about-us'];

// One page of About us: an introduction beside its photograph, then the sections in the layout that suits them.
export default async function AboutPage({ params }: { params: Promise<{ slug: string }> }) {
  const { slug } = await params;
  const pages = aboutOrder(await getCachedAboutPages());
  const page = pages.find(item => item.slug === slug);
  if (!pages.length && slug === 'what-we-do') {
    return <article><h1>About us</h1><p className="lede">This page is being updated.</p></article>;
  }
  if (!page) notFound();

  const { sections, ...intro } = aboutContent(page.content);
  const { paragraphs: [lead, ...paragraphs] } = intro;
  const cards = [intro, ...sections].flatMap(part => part.cards);
  // The page stays readable when the photographs of the places cannot be loaded.
  const sites = cards.some(card => card.site) ? await fetchAllSites().then(result => result.items).catch(() => []) : [];
  const Below = layouts[page.slug];
  const chapters = page.slug === 'what-we-do' && !!page.heroImage && sections.some(section => section.photo);

  // Every photograph that the text beside the frame can ask for. Those below it show in their own place.
  const beside = Below ? [intro] : [intro, ...sections];
  const own = photoOf(page);
  const photos: Record<string, StagePhoto> = own ? { [aboutKey(page.slug)]: own } : {};
  if (!Below) for (const { photo, title } of sections) if (photo) photos[photo] = { src: photo, alt: title };
  for (const card of beside.flatMap(part => part.cards)) {
    const site = sites.find(item => item.slug === card.site);
    if (card.picture) photos[card.picture] = { src: card.picture, alt: card.title };
    else if (site) Object.assign(photos, stagePhotos(site, 1));
  }
  const next = pages[(pages.indexOf(page) + 1) % pages.length];
  const ordered = inOrder.includes(page.slug);
  const text = <>
    {lead && <p className="lead-line">{lead}</p>}
    <TextPart part={{ ...intro, paragraphs }} sites={sites} ordered={ordered} />
  </>;

  return (
    <>
      <Stage photos={photos} chapters={chapters} cover={<><h1>{page.title}</h1><p><a href="/about">About us</a></p></>}>
        {chapters && <Sections label="On this page" title={page.title} items={sections.map(({ id, title }) => ({ id, name: title }))} />}
        <section className="chapter" aria-label={page.title} data-step="" data-photo={own && aboutKey(page.slug)}>
          {chapters ? <div className="text">{text}</div> : text}
        </section>
        {!Below && (chapters ? <Chapters sections={sections} sites={sites} /> : <Columns sections={sections} sites={sites} ordered={ordered} />)}
      </Stage>
      {Below && sections.length > 0 && <Below sections={sections} sites={sites} />}
      {next !== page && <NextPage href={'/about/' + next.slug} label="About us" name={next.title} photoKey={aboutKey(next.slug)} photo={photoOf(next)} />}
    </>
  );
}
