// The frame of every public page: a skip link for keyboard users, the header (Nav), the page content wrapped in
// RouteMotion (reveal on scroll), and the footer.

import { Suspense } from 'react';
import RouteLoading from './RouteLoading';
import { cookies } from 'next/headers';
import { API_BASE } from '@/lib/config';
import { AUTH_COOKIE_NAME } from '@/lib/domain-contracts';
import Nav from '@/components/layout/Nav';
import Footer from '@/components/layout/Footer';
import RouteMotion from './RouteMotion';

async function hasSession() {
  const ticket = (await cookies()).get(AUTH_COOKIE_NAME)?.value;
  if (!ticket) return false;
  try {
    const response = await fetch(API_BASE + '/api/v1/auth/me', {
      headers: { Cookie: `${AUTH_COOKIE_NAME}=` + encodeURIComponent(ticket) },
      cache: 'no-store',
      redirect: 'error',
      signal: AbortSignal.timeout(2000),
    });
    return response.ok;
  } catch {
    return false;
  }
}

export default async function PublicShell({ children }: { children: React.ReactNode }) {
  const signedIn = await hasSession();
  return <>
    <a className="skip-link" href="#main-content">Skip to content</a>
    <Nav signedIn={signedIn} />
    <main id="main-content" className="container">
      <Suspense fallback={<RouteLoading />}>
        <RouteMotion>{children}</RouteMotion>
      </Suspense>
    </main>
    <Footer signedIn={signedIn} />
  </>;
}
