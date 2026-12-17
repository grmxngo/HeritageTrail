// Site footer: the brand line, three link columns that mirror the three ways of using the site (explore the
// places, read about the organisation, manage a member account), and the copyright line.
import styles from './Footer.module.css';
import Link from 'next/link';
import BrandMark from '@/components/brand/BrandMark';

export default function Footer({ signedIn }: { signedIn: boolean }) {
  return (
    <footer className="site-foot">
      <div className="foot-in">
        <div>
          <p className={`wordmark ${styles.brand}`}><BrandMark />HeritageTrail</p>
          <p className={styles.description}>
            A field guide to history, architecture and culture.
          </p>
        </div>
        <div>
          <p className="foot-head">Discover</p>
          <Link prefetch={false} href="/sites">Heritage Sites</Link>
          <Link prefetch={false} href="/explore">Explore</Link>
          <Link prefetch={false} href="/events">Events</Link>
          <Link prefetch={false} href="/gallery">Gallery</Link>
          <Link href="/credits" prefetch={false}>Sources &amp; credits</Link>
        </div>
        <div>
          <p className="foot-head">Organisation</p>
          <Link prefetch={false} href="/about">About us</Link>
          <Link prefetch={false} href="/contact">Contact us</Link>
        </div>
        <div>
          <p className="foot-head">Members</p>
          {signedIn ? <Link prefetch={false} href="/account">Account</Link> : (
            <>
              <Link prefetch={false} href="/register">Register</Link>
              <Link prefetch={false} href="/login">Log in</Link>
            </>
          )}
          <Link prefetch={false} href="/privacy">Privacy</Link>
          <Link prefetch={false} href="/terms">Terms</Link>
        </div>
      </div>
      <div className="foot-base">
        <span>© {new Date().getFullYear()} HeritageTrail</span>
      </div>
    </footer>
  );
}
