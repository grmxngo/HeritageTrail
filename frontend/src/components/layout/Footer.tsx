// Site footer: how to write to us and the About pages, both as staff keep them, then the two legal pages.
import BrandMark from '@/components/brand/BrandMark';
import type { AboutPage } from '@/lib/api/contracts';

export default function Footer({ email, about = [] }: { email?: string; about?: Pick<AboutPage, 'slug' | 'title'>[] }) {
  return (
    <footer id="site-foot" className="site-foot">
      <div className="foot-in">
        <section aria-labelledby="foot-contact">
          <h2 id="foot-contact">Contact us</h2>
          <div>
            {email && <a href={'mailto:' + email}>{email}</a>}
            <a href="/contact">Send a message</a>
          </div>
        </section>
        <nav aria-labelledby="foot-about">
          <h2 id="foot-about">About us</h2>
          <div>
            {about.length ? about.map(page => <a key={page.slug} href={'/about/' + page.slug}>{page.title}</a>) : <a href="/about">About HeritageTrail</a>}
          </div>
        </nav>
        <div className="foot-last">
          <span className="wordmark"><BrandMark />HeritageTrail</span>
          <a href="/privacy">Privacy</a>
          <a href="/terms">Terms</a>
        </div>
      </div>
    </footer>
  );
}
