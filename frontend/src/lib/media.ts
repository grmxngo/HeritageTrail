import { MEDIA_BASE } from './config';
import { MEDIA_PREFIXES } from './domain-contracts';

// Staff may also use a full web address.
const isRemote = (path: string) => /^https?:\/\//i.test(path);

// The address of a stored file, served through this website.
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

// Serve staff uploads directly through the same-origin proxy, including after a host change.
const directImage = (path: string) => path.startsWith('/images/uploads/') || isRemote(path);

// Properties for a full-size picture.
export function imageProps(path: string) {
  return { src: media(path), unoptimized: directImage(path) };
}

// Small controls use the existing preview as the source for responsive widths.
export function thumbnailProps(path: string) {
  return { src: mediaThumb(path), unoptimized: directImage(path) };
}

// The small preview of a picture, or the picture itself when it has none.
export function mediaThumb(path: string) {
  const { images, thumbs } = MEDIA_PREFIXES;
  if (!MEDIA_PREFIXES.thumbnailRoots.some(root => path.startsWith(root))) return media(path);
  return media(thumbs + path.slice(images.length).replace(/\.[^.]+$/, '') + '.webp');
}
