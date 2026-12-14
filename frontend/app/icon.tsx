import { ImageResponse } from 'next/og';
import { readFile } from 'node:fs/promises';
import path from 'node:path';

export const size = { width: 32, height: 32 };
export const contentType = 'image/png';

export default async function Icon() {
  const mark = await readFile(path.join(process.cwd(), 'public/brand/identity/mark.svg'), 'utf8');
  return new ImageResponse(
    <div style={{ display: 'flex', width: '100%', height: '100%', background: '#344c3c', alignItems: 'center', justifyContent: 'center', borderRadius: 6 }}>
      <img src={`data:image/svg+xml;base64,${Buffer.from(mark.replaceAll('currentColor', '#f6f2e9')).toString('base64')}`} alt="" width="24" height="24" />
    </div>,
    size,
  );
}
