import { MEDIA_BASE } from './config';
import { MEDIA_PREFIXES } from './domain-contracts';

const isRemote = (path: string) => /^https?:\/\//i.test(path);

export function media(path: string) {
  if (isRemote(path)) return path;
  return MEDIA_BASE + (path.startsWith('/') ? path : '/' + path);
}

// Local photographs use Next's responsive image sizes. Uploaded images already have a public URL.
export function imageProps(path: string) {
  return { src: media(path), unoptimized: isRemote(path) };
}

export function mediaThumb(path: string) {
  const { images, thumbs } = MEDIA_PREFIXES;
  if (!path.startsWith(images) || path.startsWith(thumbs)) return media(path);
  return media(thumbs + path.slice(images.length).replace(/\.[^.]+$/, '') + '.webp');
}
