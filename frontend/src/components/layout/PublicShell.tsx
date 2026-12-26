import { currentUser } from '@/lib/api/session';
import { organisation } from '@/lib/api/server-cache';
import { aboutOrder } from '@/features/about/lib/about-content';
import Nav from '@/components/layout/Nav';
import Footer from '@/components/layout/Footer';

// Menu, page content and footer, shared by every public page.
export default async function PublicShell({ children }: { children: React.ReactNode }) {
  const [user, { email, about }] = await Promise.all([currentUser(), organisation()]);
  return <>
    <a className="skip-link" href="#main-content">Skip to content</a>
    <Nav user={user} />
    <main id="main-content" className="container">
      <div className="route-content">{children}</div>
    </main>
    <Footer email={email} about={aboutOrder(about)} />
  </>;
}
