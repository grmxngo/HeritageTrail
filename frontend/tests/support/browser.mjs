import fs from 'node:fs';
import { chromium } from 'playwright';

// Honour the selected binary, otherwise use Playwright's own Chromium or the installed Chrome channel.
// HT_SHOW_BROWSER=1 opens a visible window, for a demonstration or a recording.
export function launchBrowser() {
  const headless = process.env.HT_SHOW_BROWSER !== '1';
  if (process.env.CHROME_PATH) return chromium.launch({ headless, executablePath: process.env.CHROME_PATH });
  if (fs.existsSync(chromium.executablePath())) return chromium.launch({ headless, executablePath: chromium.executablePath() });
  return chromium.launch({ headless, channel: 'chrome' });
}

export async function navigate(page, url, expectedStatus = 200, destination = new URL(url).pathname) {
  const response = await page.goto(url, { waitUntil: 'load', timeout: 30000 });
  if (!response || response.status() !== expectedStatus) throw new Error(`Expected HTTP ${expectedStatus}, received ${response?.status()} at ${url}`);
  if (new URL(page.url()).pathname !== destination) throw new Error(`Unexpected redirect: ${url} -> ${page.url()}`);
  await page.evaluate(() => document.fonts.ready);
  await page.locator('h1').first().waitFor({ state: 'visible', timeout: 10000 });
}

export async function revealContent(page) {
  const height = await page.evaluate(() => document.documentElement.scrollHeight);
  for (let y = 0; y < height; y += 700) {
    await page.evaluate(y => scrollTo({ top: y, behavior: 'instant' }), y);
    await page.waitForTimeout(40);
  }
  await page.evaluate(async () => {
    await Promise.all([...document.images].filter(i => i.complete).map(i => i.decode().catch(() => {})));
    scrollTo({ top: 0, behavior: 'instant' });
  });
  // IntersectionObserver may schedule staggered reveals after the final scroll.
  // Measure the finished text, without disabling motion or waiting on scroll timelines.
  await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve()))));
  await page.waitForFunction(() => !document.getAnimations().some(animation =>
    animation.timeline === document.timeline &&
    Number.isFinite(animation.effect?.getComputedTiming().endTime) &&
    (animation.pending || animation.playState === 'running')
  ), null, { timeout: 10000 });
}
