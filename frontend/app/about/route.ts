import { fetchAboutPages } from '@/lib/api';

// Redirect before React streams a layout for the index URL.
export async function GET() {
  const pages = await fetchAboutPages();
  const slug = pages[0]?.slug ?? 'what-we-do';
  return new Response(null, { status: 307, headers: { Location: '/about/' + encodeURIComponent(slug) } });
}
