import Image from 'next/image';
import { imageProps } from '@/lib/media';
import illustrations from '@/features/about/illustrations.json';
import styles from './AboutImage.module.css';

export function drawing(src?: string) {
  return (illustrations as Record<string, string>)[src || ''];
}

export default function AboutImage({ src, priority = false }: { src?: string; priority?: boolean }) {
  if (!src) return null;
  const illustration = drawing(src);
  return (
    <div className={`${illustration ? styles.illustration : styles.hero} ${priority ? 'editorial-entry' : 'chapter-entry'}`}>
      {illustration
        ? <img src={illustration} alt="" width="1200" height="500" loading={priority ? 'eager' : 'lazy'} />
        : <Image {...imageProps(src)} alt="" width={1600} height={686} sizes="(max-width: 850px) 100vw, 60vw" priority={priority} />}
    </div>
  );
}
