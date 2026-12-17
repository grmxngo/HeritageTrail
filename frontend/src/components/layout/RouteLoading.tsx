// Announce route loading with the animated brand mark above a calm editorial skeleton grid.
import MotionMark from '@/components/brand/MotionMark';
import styles from './loading.module.css';

export default function Loading() {
  return (
    <div className={styles.loading} role="status" aria-live="polite">
      <div className={styles.brand}>
        <MotionMark variant="loop" className={styles.mark} />
        <p className={styles.name}>HeritageTrail</p>
        <p className={styles.label}>Loading…</p>
      </div>
      <div className={styles.skeleton} aria-hidden="true">
        <div className={styles.skeletonHeader}>
          <span className={styles.skeletonEyebrow} />
          <span className={styles.skeletonTitle} />
        </div>
        <div className={styles.skeletonCards}>
          <span className={styles.skeletonCard} />
          <span className={styles.skeletonCard} />
          <span className={styles.skeletonCard} />
        </div>
      </div>
    </div>
  );
}
