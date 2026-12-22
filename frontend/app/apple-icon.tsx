import { ImageResponse } from 'next/og';
import { readFile } from 'node:fs/promises';
import path from 'node:path';

// Icon used when the site is added to an iPhone or iPad home screen.
export const size = { width: 180, height: 180 };
export const contentType = 'image/png';

export default async function AppleIcon() {
  // Recolour the logo and draw it as a PNG, because iOS does not accept SVG icons.
  const mark = await readFile(path.join(process.cwd(), 'public/brand/identity/mark.svg'), 'utf8');
  return new ImageResponse(
    <div style={{ display: 'flex', width: '100%', height: '100%', background: '#344c3c', alignItems: 'center', justifyContent: 'center', borderRadius: 34 }}>
      <img src={`data:image/svg+xml;base64,${Buffer.from(mark.replaceAll('currentColor', '#f6f2e9')).toString('base64')}`} alt="" width="128" height="128" />
    </div>,
    size,
  );
}
