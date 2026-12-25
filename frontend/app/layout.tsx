// Root layout of the public website: the <html> and <body> tags, the two brand fonts and the page metadata.
// Every route renders inside PublicShell (navigation, content and footer).
import type { Metadata, Viewport } from 'next';
import { PUBLIC_SITE_URL } from '@/lib/seo';
import '../public/brand/fonts/fonts.css';
import './globals.css';
import { pageTransitions } from '@/components/stage/page-transitions';
import PublicShell from '@/components/layout/PublicShell';

// Default metadata; each page can narrow the title ("Heritage Sites | HeritageTrail").
export const metadata: Metadata = {
  title: { default: 'HeritageTrail', template: '%s | HeritageTrail' },
  description:
    'Explore the history, architecture and culture of heritage sites. Find guided walks, talks and exhibitions organised by HeritageTrail.',
  metadataBase: new URL(PUBLIC_SITE_URL),
  alternates: { canonical: '/' },
  icons: { icon: { url: '/brand/identity/favicon.svg?v=2', type: 'image/svg+xml' } },
  openGraph: {
    title: 'HeritageTrail',
    description: 'Explore heritage sites and discover our guided walks, talks and exhibitions.',
    type: 'website',
    siteName: 'HeritageTrail',
  },
  twitter: { card: 'summary_large_image' },
};

export const viewport: Viewport = {
  themeColor: '#344c3c',
  width: 'device-width',
  initialScale: 1,
};

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en">
      {/* The page before stays on screen until this one is parsed down to the footer, or a slow first answer would show an empty page. */}
      <head><link rel="expect" href="#site-foot" blocking="render" /></head>
      <body>
        <script dangerouslySetInnerHTML={{ __html: `(${pageTransitions})()` }} />
        <PublicShell>{children}</PublicShell>
      </body>
    </html>
  );
}
