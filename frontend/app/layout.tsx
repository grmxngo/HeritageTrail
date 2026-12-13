// Root layout of the public website: the <html> and <body> tags, the two brand fonts and the page metadata.
// Every route renders inside PublicShell (navigation, route motion, footer).
import type { Metadata, Viewport } from 'next';
import localFont from 'next/font/local';
import './globals.css';
import PublicShell from '@/components/layout/PublicShell';
import { INTRO_FLAG_SCRIPT } from '@/features/home/introFlag';

// Fonts are self-hosted in public/brand/fonts.
// next/font/local emits a @font-face rule and a CSS variable per family and prevents any layout shift while
// they load. Newsreader (serif) carries headings, Manrope (sans) carries text and controls.
const newsreader = localFont({
  src: [
    { path: '../public/brand/fonts/newsreader.woff2', style: 'normal', weight: '200 800' },
    { path: '../public/brand/fonts/newsreader-italic.woff2', style: 'italic', weight: '200 800' },
  ],
  variable: '--font-newsreader',
  display: 'swap',
});

const manrope = localFont({
  src: '../public/brand/fonts/manrope.woff2',
  variable: '--font-manrope',
  weight: '200 800',
  display: 'swap',
});

// Default metadata; each page can narrow the title ("Heritage Sites | HeritageTrail").
export const metadata: Metadata = {
  title: { default: 'HeritageTrail', template: '%s | HeritageTrail' },
  description:
    'Explore heritage places through their history, architecture and living cultures. Discover events, share a site and join the conversation.',
  metadataBase: new URL(process.env.HT_PUBLIC_URL || 'http://127.0.0.1:3200'),
  alternates: { canonical: '/' },
  icons: { icon: '/brand/identity/favicon.svg' },
  openGraph: {
    title: 'HeritageTrail',
    description: 'History, in place. Explore the world’s heritage.',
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
  // The font variables are set on <html>, not <body>, on purpose. The design tokens are declared on :root
  // (--font-display: var(--font-newsreader), …) and CSS resolves var() where it is declared, so the variables
  // must exist on the same element or an ancestor of it. On <body> they were invisible to :root and the whole
  // site silently fell back to Georgia and Segoe UI.
  return (
    // The first-visit script intentionally adds a session-only class before hydration.
    <html lang="en" className={`${newsreader.variable} ${manrope.variable}`} suppressHydrationWarning>
      <head>
        {/* Marks the first visit of a session before the first paint, so the home intro can hide the page from
            the very first frame (see src/features/home/introFlag.ts). It sets one class and nothing else. */}
        <script dangerouslySetInnerHTML={{ __html: INTRO_FLAG_SCRIPT }} />
      </head>
      <body>
        <PublicShell>{children}</PublicShell>
      </body>
    </html>
  );
}
