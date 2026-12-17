'use client';

import { useLayoutEffect, useRef, useState } from 'react';
import MotionMark from '@/components/brand/MotionMark';
import { INTRO_CLASS } from '../introFlag';
import styles from './Intro.module.css';

// Width of the opening of the portal inside the 64-unit logo (between the inner faces of the pillars).
const OPENING_HALF_WIDTH = 16;
const OPENING_BOTTOM = 57;
// The inner arch has radius 16 and its centre at y = 27, so the top of the opening is at y = 11.
const OPENING_TOP = 11;

// Number of straight segments that approximate the semicircle of the arch.
const ARC_SEGMENTS = 28;

/**
 * Builds the point list of a portal (an arch on two straight sides) with its base centre at (cx, baseY),
 * starting and ending at that centre. The list always has the same length, so two portals can be interpolated.
 * The loop runs counter-clockwise on screen (right foot, up, over the arch, down, left foot): the opposite of
 * the outer rectangle in clipAround, which is what leaves the portal out of the shape.
 */
function portalPoints(cx: number, baseY: number, halfWidth: number, top: number): string[] {
  // The height at which the straight sides end and the arch begins.
  const springing = top + halfWidth;
  const points: string[] = [`${cx}px ${baseY}px`]; // base centre

  points.push(`${cx + halfWidth}px ${baseY}px`); // right foot
  points.push(`${cx + halfWidth}px ${springing}px`); // right springing
  // The semicircle, from right to left.
  for (let step = 1; step < ARC_SEGMENTS; step += 1) {
    const angle = (Math.PI * step) / ARC_SEGMENTS;
    points.push(`${cx + halfWidth * Math.cos(angle)}px ${springing - halfWidth * Math.sin(angle)}px`);
  }
  points.push(`${cx - halfWidth}px ${springing}px`); // left springing
  points.push(`${cx - halfWidth}px ${baseY}px`); // left foot
  points.push(`${cx}px ${baseY}px`); // back to the base centre
  return points;
}

/**
 * The clip value of the cover: the whole viewport except the portal — one "keyhole" polygon. It walks round the
 * outside of the viewport, then in along a zero-width corridor to the portal, round the portal in the opposite
 * direction, and back out along the same corridor. The corridor encloses no area, so nothing shows there, and
 * the portal, walked against the outer direction, is left out of the shape: it is the hole the page shows through.
 */
function clipAround(viewport: { width: number; height: number }, portal: string[]): string {
  const { width, height } = viewport;
  // Bottom centre of the viewport, straight below the portal's base centre.
  const anchor = `${width / 2}px ${height}px`;
  const points = [
    `0px 0px`,
    `${width}px 0px`,
    `${width}px ${height}px`,
    anchor,
    ...portal,
    anchor,
    `0px ${height}px`,
  ];
  return `polygon(${points.join(', ')})`;
}

export default function Intro() {
  const [viewport, setViewport] = useState<{ width: number; height: number } | null>(null);
  const [opening, setOpening] = useState(false);
  const dialog = useRef<HTMLDialogElement>(null);
  const sheet = useRef<HTMLDivElement>(null);
  const motion = useRef<Animation | null>(null);

  function finish() {
    setViewport(null);
  }

  useLayoutEffect(() => {
    if (document.documentElement.classList.contains(INTRO_CLASS)) {
      setViewport({ width: window.innerWidth, height: window.innerHeight });
    }
  }, []);

  useLayoutEffect(() => {
    const root = document.documentElement;
    const cover = dialog.current;
    if (!viewport || !cover) return;
    const preference = matchMedia('(prefers-reduced-motion: reduce)');
    if (preference.matches || !cover.showModal) {
      root.classList.remove(INTRO_CLASS);
      finish();
      return;
    }

    // The modal keeps the underlying links inert even inside the expanding arch.
    cover.showModal();
    root.classList.add(INTRO_CLASS + '-stage');
    const safety = window.setTimeout(finish, 3200);
    preference.addEventListener('change', finish);
    window.addEventListener('resize', finish);
    window.addEventListener('pagehide', finish);
    return () => {
      window.clearTimeout(safety);
      preference.removeEventListener('change', finish);
      window.removeEventListener('resize', finish);
      window.removeEventListener('pagehide', finish);
      motion.current?.cancel();
      motion.current = null;
      cover.close();
      root.classList.remove(INTRO_CLASS, INTRO_CLASS + '-stage');
    };
  }, [viewport]);

  const size = viewport ? Math.min(Math.max(viewport.width * 0.18, 140), 220) : 0;

  function openPortal() {
    const element = sheet.current;
    if (!element || !viewport || !element.animate) return finish();
    if (motion.current) return;
    setOpening(true);
    const scale = size / 64;
    const cx = viewport.width / 2;
    const baseY = viewport.height / 2 - size / 2 + OPENING_BOTTOM * scale;
    const top = viewport.height / 2 - size / 2 + OPENING_TOP * scale;

    const small = portalPoints(cx, baseY, OPENING_HALF_WIDTH * scale, top);
    // A portal so large that its arch lies far above the viewport: inside the viewport it is everything.
    const large = portalPoints(cx, viewport.height * 2, viewport.width, -viewport.height * 2);

    // Keep the logo's own centre as the fixed point while the hole grows: the base moves down as it opens.
    const animation = element.animate(
      [
        { clipPath: clipAround(viewport, small) },
        { clipPath: clipAround(viewport, large) },
      ],
      { duration: 600, easing: 'cubic-bezier(0.65, 0, 0.35, 1)', fill: 'forwards' },
    );
    motion.current = animation;
    animation.onfinish = finish;
  }

  if (!viewport) return null;

  return (
    <dialog ref={dialog} aria-label="HeritageTrail" onClick={finish} onCancel={finish}
      className={styles.layer + (opening ? ' ' + styles.opening : '')}>
      <div ref={sheet} className={styles.sheet} />
      <div className={styles.mark} style={{ width: size, height: size }}>
        <MotionMark variant="draw" onDone={openPortal} />
      </div>
      <p className={styles.line} style={{ top: `calc(50% + ${size / 2}px + 1rem)` }}>Places hold our stories.</p>
      <button type="button" className={styles.skip} aria-label="Skip the introduction">Skip</button>
    </dialog>
  );
}
