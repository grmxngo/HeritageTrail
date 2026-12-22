import Image from 'next/image';
import { imageProps } from '@/lib/media';
import styles from './AboutImage.module.css';

// Drawings are SVG files and need no resizing; photographs do.
export function isIllustration(src?: string) {
  return src?.startsWith('/brand/illustrations/');
}

// Picture for an About page. The alt text is empty because the picture is decoration.
export default function AboutImage({ src, priority = false }: { src?: string; priority?: boolean }) {
  if (!src) return null;
  const illustration = isIllustration(src);
  return (
    <div className={`${illustration ? styles.illustration : styles.hero} ${priority ? 'editorial-entry' : 'chapter-entry'}`}>
      {illustration
        ? <img src={src} alt="" width="1200" height="500" loading={priority ? 'eager' : 'lazy'} />
        : <Image {...imageProps(src)} alt="" width={1600} height={686} sizes="(max-width: 850px) 100vw, 60vw" priority={priority} />}
    </div>
  );
}
