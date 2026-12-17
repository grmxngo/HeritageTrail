// The 404 page of the public website. The static portal mark sits above a calm, framed contour canvas,
// and two links lead back to known pages.
import styles from './not-found.module.css';
import MotionMark from '@/components/brand/MotionMark';
import Link from 'next/link';

export const metadata = { title: 'Page not found' };

export default function NotFound() {
  return (
    <section className={styles.emptyState} aria-labelledby="not-found-title">
      <span className={styles.contours} aria-hidden="true" />
      <MotionMark variant="static" className={styles.mark} />
      <p className="eyebrow">404 · Page not found</p>
      <h1 id="not-found-title" className={styles.title}>Page not found.</h1>
      <p className={`lede ${styles.description}`}>
        This page may have moved. Explore the sites to find your way back.
      </p>
      <div className={styles.actions}>
        <Link href="/" className="btn">Back to home</Link>
        <Link href="/sites" className="btn btn-ghost">Browse sites</Link>
      </div>
    </section>
  );
}
