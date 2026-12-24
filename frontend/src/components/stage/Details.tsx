import type { ReactNode } from 'react';
import styles from './Details.module.css';

export type Detail = [name: string, value: ReactNode];

/** Facts a visitor looks up: the name on the left, the value on the right. */
export default function Details({ items }: { items: Detail[] }) {
  return (
    <dl className={styles.details}>
      {items.map(([name, value]) => <div key={name}><dt>{name}</dt><dd>{value}</dd></div>)}
    </dl>
  );
}
