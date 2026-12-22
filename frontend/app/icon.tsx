import { ImageResponse } from 'next/og';
import { readFile } from 'node:fs/promises';
import path from 'node:path';

// Small PNG icon for browser tabs, drawn from the same logo file as the rest of the site.
export const size = { width: 32, height: 32 };
export const contentType = 'image/png';

export default async function Icon() {
  const mark = await readFile(path.join(process.cwd(), 'public/brand/identity/mark.svg'), 'utf8');
  return new ImageResponse(
    <div style={{ display: 'flex', width: '100%', height: '100%', alignItems: 'center', justifyContent: 'center' }}>
      <img src={`data:image/svg+xml;base64,${Buffer.from(mark.replaceAll('currentColor', '#344c3c')).toString('base64')}`} alt="" width="32" height="32" />
    </div>,
    size,
  );
}
