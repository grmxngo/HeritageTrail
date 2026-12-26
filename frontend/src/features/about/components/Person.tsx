import Portrait from './Portrait';
import styles from './Person.module.css';

/** A member of the team in a line of text: the small portrait, then the name. */
export default function Person({ name, picture }: { name: string; picture?: string }) {
  return <span className={styles.person}><Portrait name={name} picture={picture} />{name}</span>;
}
