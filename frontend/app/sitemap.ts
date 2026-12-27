import type { MetadataRoute } from 'next';
import { fetchStories, fetchAboutPages, fetchEvents, fetchAllSites } from '@/lib/api';
import { PUBLIC_SITE_URL as baseUrl } from '@/lib/seo';

export const dynamic = 'force-dynamic';

// Lists every public page for search engines.
export default async function sitemap(): Promise<MetadataRoute.Sitemap> {
  const staticRoutes: MetadataRoute.Sitemap = [
    { url: `${baseUrl}/`, changeFrequency: 'weekly', priority: 1 },
    { url: `${baseUrl}/sites`, changeFrequency: 'weekly', priority: 0.9 },
    { url: `${baseUrl}/explore`, changeFrequency: 'weekly', priority: 0.85 },
    { url: `${baseUrl}/events`, changeFrequency: 'daily', priority: 0.9 },
    { url: `${baseUrl}/gallery`, changeFrequency: 'weekly', priority: 0.8 },
    { url: `${baseUrl}/about`, changeFrequency: 'monthly', priority: 0.7 },
    { url: `${baseUrl}/contact`, changeFrequency: 'monthly', priority: 0.6 },
    { url: `${baseUrl}/privacy`, changeFrequency: 'yearly', priority: 0.3 },
    { url: `${baseUrl}/terms`, changeFrequency: 'yearly', priority: 0.3 },
  ];

  // If one list cannot be loaded, the sitemap still contains the others.
  const [sites, events, aboutPages, stories] = await Promise.all([
    fetchAllSites().then((r) => r.items).catch(() => []),
    fetchEvents(true).then((r) => r.items).catch(() => []),
    fetchAboutPages().catch(() => []),
    fetchStories().catch(() => []),
  ]);

  return [
    ...staticRoutes,
    { url: `${baseUrl}/stories` },
    ...stories.map(s => ({ url: baseUrl + '/stories/' + s.id })),
    ...sites.map((site) => ({
      url: `${baseUrl}/sites/${site.slug}`,
      changeFrequency: 'monthly' as const,
      priority: 0.8,
    })),
    ...events.map((event) => ({
      url: `${baseUrl}/events/${event.slug}`,
      changeFrequency: 'weekly' as const,
      priority: 0.75,
    })),
    ...aboutPages.map((page) => ({
      url: `${baseUrl}/about/${page.slug}`,
      changeFrequency: 'monthly' as const,
      priority: 0.6,
    })),
  ];
}
