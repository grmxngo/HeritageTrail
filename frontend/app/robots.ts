import type { MetadataRoute } from 'next';

export default function robots(): MetadataRoute.Robots {
  const baseUrl = (process.env.HT_PUBLIC_URL || 'http://127.0.0.1:3000').replace(/\/$/, '');
  return {
    rules: [
      {
        userAgent: '*',
        allow: '/',
        disallow: ['/account', '/login', '/register', '/backend/'],
      },
    ],
    sitemap: `${baseUrl}/sitemap.xml`,
  };
}
