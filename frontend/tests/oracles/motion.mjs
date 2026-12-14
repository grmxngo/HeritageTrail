import path from 'node:path';
import { build } from 'esbuild';
import sharp from 'sharp';

export async function motionGeometry(page, root, web, minimum, output) {
  const built = await build({ stdin: {
    contents: `import React from 'react'; import {createRoot} from 'react-dom/client';
      import MotionMark from './src/components/brand/MotionMark';
      import './src/styles/tokens.generated.css';
      createRoot(document.getElementById('root')).render(<><div id="draw"><MotionMark variant="draw"/></div><div id="static"><MotionMark variant="static"/></div></>);`,
    resolveDir: path.join(root, 'frontend'), loader: 'tsx' }, bundle: true, write: false,
    outdir: 'audit-memory', jsx: 'automatic', define: { 'process.env.NODE_ENV': '"production"' } });
  const js = built.outputFiles.find(f => f.path.endsWith('.js')).text;
  const css = built.outputFiles.find(f => f.path.endsWith('.css')).text;
  const url = `${web}/__audit_component__`;
  await page.route(url, route => route.fulfill({ contentType: 'text/html', body:
    `<html><head><style>${css}\nbody{margin:0;background:transparent}#root>div,#root>div>span{width:256px;height:256px;display:block;color:#000}</style></head><body><div id="root"></div><script type="module">${js.replaceAll('</script', '<\\/script')}</script></body></html>` }));
  try {
    await page.goto(url, { waitUntil: 'load' });
    await page.locator('#draw svg').waitFor();
    await page.waitForFunction(() => document.getAnimations().length > 0);
    // Capture the rendered animated strokes immediately before their crossfade to the static sprite.
    const handover = await page.evaluate(() => {
      const sprite = document.querySelector('#draw svg > use');
      const delay = sprite?.getAnimations()[0]?.effect.getTiming().delay;
      if (!delay) throw new Error('Missing mark handover animation');
      document.getAnimations().forEach(a => { a.pause(); a.currentTime = delay; });
      return delay;
    });
    const draw = await page.locator('#draw svg').screenshot({ omitBackground: true });
    const canonical = await page.locator('#static svg').screenshot({ omitBackground: true });
    await sharp(draw).toFile(path.join(output, 'motion-draw.png'));
    await sharp(canonical).toFile(path.join(output, 'motion-static.png'));
    const a = await sharp(draw).ensureAlpha().raw().toBuffer();
    const b = await sharp(canonical).ensureAlpha().raw().toBuffer();
    if (a.length !== b.length) throw new Error('Rendered mark dimensions differ');
    let intersection = 0, union = 0;
    for (let i = 3; i < a.length; i += 4) { const left = a[i] > 64, right = b[i] > 64; if (left && right) intersection++; if (left || right) union++; }
    const iou = union ? intersection / union : 0;
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await page.reload({ waitUntil: 'load' });
    await page.locator('#draw svg use').waitFor();
    const reduced = await page.evaluate(() => document.getAnimations().filter(a => a.playState === 'running').length);
    return { status: iou >= minimum && reduced === 0 ? 'PASS' : 'FAIL',
      evidence: { iou, minimum, intersection, union, reducedRunning: reduced,
        method: `Drawn mark at ${handover}ms compared with the deployed static sprite`,
        images: ['motion-draw.png', 'motion-static.png'] } };
  } finally { await page.unroute(url); await page.emulateMedia({ reducedMotion: 'no-preference' }); }
}
