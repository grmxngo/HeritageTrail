import type { MetadataRoute } from 'next';

// Name, colours and icons used when the site is installed as an app.
export default function manifest(): MetadataRoute.Manifest {
  return {
    name: 'HeritageTrail',
    short_name: 'HeritageTrail',
    description:
      'Explore heritage places through their history, architecture and living cultures. Discover events, share a site and join the conversation.',
    start_url: '/',
    display: 'standalone',
    background_color: '#f6f2e9',
    theme_color: '#344c3c',
    icons: [
      {
        src: '/brand/identity/favicon.svg',
        sizes: 'any',
        type: 'image/svg+xml',
      },
      {
        src: '/icon',
        sizes: '32x32',
        type: 'image/png',
      },
      {
        src: '/apple-icon',
        sizes: '180x180',
        type: 'image/png',
      },
    ],
  };
}
