import PublicationImage from '@/components/ui/PublicationImage';
import { media } from '@/lib/media';
import styles from './Portrait.module.css';

const initials = (name: string) => name.split(/\s+/).filter(Boolean).map(word => word[0]).filter((_, at, all) => !at || at === all.length - 1).join('');

/** The picture of a team member under the arch of the mark, or the initials when there is none. The name stands beside it. */
export default function Portrait({ name, picture }: { name: string; picture?: string }) {
  return (
    <span className={styles.portrait} aria-hidden="true">
      {picture ? <PublicationImage src={media(picture)} alt="" fill unoptimized /> : initials(name)}
    </span>
  );
}
