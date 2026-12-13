// /about without a sub-link: go straight to the first About us page ("What we do").
// Only if there are no pages at all does a short line explain that the section is being written.

import { getCachedAboutPages } from '@/lib/api/server-cache';
import { redirect } from 'next/navigation';

export const dynamic = 'force-dynamic';

export const metadata = {
  title: 'About us',
  description: 'Learn about HeritageTrail’s mission, guides, researchers, achievements and site partners.',
  alternates: { canonical: '/about' },
};

export default async function AboutIndex() {
  const pages = await getCachedAboutPages();
  if (pages.length > 0) redirect(`/about/${pages[0].slug}`);
  return <div className="reading"><p className="lede">Our story is being updated. Please check back shortly.</p></div>;
}
