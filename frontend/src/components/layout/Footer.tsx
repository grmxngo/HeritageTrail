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
          <Link href="/sites">Heritage Sites</Link>
          <Link href="/explore">Explore</Link>
          <Link href="/events">Events</Link>
          <Link href="/gallery">Gallery</Link>
          <Link href="/credits" prefetch={false}>Sources &amp; credits</Link>
        </div>
        <div>
          <p className="foot-head">Organisation</p>
          <Link href="/about">About us</Link>
          <Link href="/contact">Contact us</Link>
        </div>
        <div>
          <p className="foot-head">Members</p>
          {signedIn ? <Link href="/account">Account</Link> : (
            <>
              <Link href="/register">Register</Link>
              <Link href="/login">Log in</Link>
            </>
          )}
          <Link href="/privacy">Privacy</Link>
          <Link href="/terms">Terms</Link>
        </div>
      </div>
      <div className="foot-base">
        <span>© {new Date().getFullYear()} HeritageTrail</span>
      </div>
    </footer>
  );
}
