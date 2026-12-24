'use client';

import Image, { type ImageProps } from 'next/image';
import { type Ref, useState } from 'react';

// A successful publication cannot guarantee that storage stays online.
// Keep the surrounding caption, links and text usable after a failed request.
export default function PublicationImage({ src, alt, ...props }: ImageProps & { ref?: Ref<HTMLImageElement> }) {
  const [failed, setFailed] = useState<ImageProps['src']>();
  if (failed === src) return <span className="image-placeholder">Photograph unavailable</span>;
  return <Image {...props} src={src} alt={alt} onError={() => setFailed(src)} />;
}
