import type { CurrentUser } from '@/lib/api';
import { cookies } from 'next/headers';
import { API_BASE } from '@/lib/config';
import { AUTH_COOKIE_NAME } from '@/lib/domain-contracts';
import Nav from '@/components/layout/Nav';
import Footer from '@/components/layout/Footer';

// Asks the API if the login cookie is still valid. Any failure counts as logged out.
async function readSession(): Promise<CurrentUser | null> {
  const ticket = (await cookies()).get(AUTH_COOKIE_NAME)?.value;
  if (!ticket) return null;
  try {
    const response = await fetch(API_BASE + '/api/v1/auth/me', {
      headers: { Cookie: `${AUTH_COOKIE_NAME}=` + encodeURIComponent(ticket) },
      cache: 'no-store',
      redirect: 'error',
      signal: AbortSignal.timeout(2000),
    });
    if (!response.ok) return null;
    const user = await response.json();
    return typeof user?.role === 'string' ? user : null;
  } catch {
    return null;
  }
}

// Menu, page content and footer, shared by every public page.
export default async function PublicShell({ children }: { children: React.ReactNode }) {
  const user = await readSession();
  return <>
    <a className="skip-link" href="#main-content">Skip to content</a>
    <Nav user={user} />
    <main id="main-content" className="container">
      <div className="route-content">{children}</div>
    </main>
    <Footer signedIn={!!user} />
  </>;
}
