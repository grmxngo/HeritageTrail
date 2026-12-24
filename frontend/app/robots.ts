import { PUBLIC_SITE_URL } from '@/lib/seo';
import type { MetadataRoute } from 'next';

// Tells search engines to skip private pages and where to find the sitemap.
export default function robots(): MetadataRoute.Robots {
  return {
    rules: [
      {
        userAgent: '*',
        allow: '/',
        disallow: ['/account', '/login', '/register', '/forgot-password', '/reset-password', '/backend/'],
      },
    ],
    sitemap: `${PUBLIC_SITE_URL}/sitemap.xml`,
  };
}
