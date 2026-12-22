import styles from './layout.module.css';
import { getCachedAboutPages } from '@/lib/api/server-cache';
import AboutNav from '@/features/about/components/AboutNav';

// Frame for each About page: the text on the left and links to the other About pages on the right.
export default async function AboutLayout({ children }: { children: React.ReactNode }) {
  const pages = await getCachedAboutPages();
  return (
    <div className={["reading", styles.layout].join(" ")}>
      <div className={styles.content}>{children}</div>
      <aside className={styles.sidebar}>
        <p className={`eyebrow ${styles.heading}`}>Pages</p>
        <ul className={styles.links}>
          <AboutNav pages={pages} itemClassName={styles.heading} linkClassName={styles.link} />
        </ul>
      </aside>
    </div>
  );
}
