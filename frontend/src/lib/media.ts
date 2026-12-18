import { MEDIA_BASE } from './config';
import { MEDIA_PREFIXES } from './domain-contracts';

const isRemote = (path: string) => /^https?:\/\//i.test(path);

export function media(path: string) {
  if (isRemote(path)) return path;
  return MEDIA_BASE + (path.startsWith('/') ? path : '/' + path);
}

// A portrait crop needs more source pixels. Avoid decoding a 2560px cover on high-DPI laptops.
export const coverSizes = [
  '(max-width: 700px) and (max-resolution: 1.5dppx) 960px',
  '(min-width: 1280px) and (min-resolution: 1.5dppx) 70vw',
  '100vw',
].join(', ');

// Catalogue photographs use Next's responsive image sizes. Uploaded images already have a public URL.
export function imageProps(path: string) {
  return { src: media(path), unoptimized: isRemote(path) };
}

// Small controls use the existing preview as the source for responsive widths.
export function thumbnailProps(path: string) {
  return { src: mediaThumb(path), unoptimized: isRemote(path) };
}

export function mediaThumb(path: string) {
  const { images, thumbs } = MEDIA_PREFIXES;
  if (!MEDIA_PREFIXES.thumbnailRoots.some(root => path.startsWith(root))) return media(path);
  return media(thumbs + path.slice(images.length).replace(/\.[^.]+$/, '') + '.webp');
}
