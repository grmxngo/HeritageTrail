// The share image of the site (Open Graph, 1200 × 630): shown when a link to HeritageTrail is posted in a chat or
// a social network. It is rendered once at build time from the brand files, in the art direction's colours and
// typeface: the mark, the headline "Heritage sites and programmes" and the contour drawing.

import { ImageResponse } from 'next/og';
import { readFile } from 'node:fs/promises';
import path from 'node:path';

export const alt = 'HeritageTrail — Heritage sites and programmes';
export const size = { width: 1200, height: 630 };
export const contentType = 'image/png';

export default async function Image() {
  // Everything is drawn with the brand assets; the display font is kept in src/assets so it is not served publicly.
  const font = await readFile(path.join(process.cwd(), 'src/assets/fonts/newsreader-regular.ttf'));
  const mark = await readFile(path.join(process.cwd(), 'public/brand/identity/mark.svg'), 'utf8');
  const contour = await readFile(path.join(process.cwd(), 'public/brand/backgrounds/contours.svg'));
  return new ImageResponse(
    <div style={{ display: 'flex', width: '100%', height: '100%', background: '#f6f2e9', color: '#303b31', padding: '70px', flexDirection: 'column', justifyContent: 'space-between', fontFamily: 'Newsreader' }}>
      <img src={`data:image/svg+xml;base64,${contour.toString('base64')}`} alt="" width="650" height="430" style={{ position: 'absolute', right: -60, bottom: -90, opacity: .6 }} />
      <div style={{ display: 'flex', alignItems: 'center', gap: 22, fontSize: 52 }}>
        <img src={`data:image/svg+xml;base64,${Buffer.from(mark.replaceAll('currentColor', '#344c3c')).toString('base64')}`} alt="" width="70" height="70" />HeritageTrail
      </div>
      <div style={{ display: 'flex', flexDirection: 'column', fontSize: 108, lineHeight: 1.05 }}><span>Heritage sites</span><span>and programmes</span></div>
      <div style={{ display: 'flex', fontSize: 28 }}>History, architecture and culture in one guide per site.</div>
    </div>,
    { ...size, fonts: [{ name: 'Newsreader', data: font, style: 'normal', weight: 400 }] },
  );
}
