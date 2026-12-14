// Animated portal brand mark: draw (intro/404), loop (loading), or static.
// Every element matches the exact 64x64 coordinates of shared/brand/identity/mark.svg, using an SVG mask
// to reveal the tapered perspective trail so both "draw" and "loop" share 100% geometric identity with #mark.
'use client';
import { useEffect, useId, useState } from 'react';
import styles from './MotionMark.module.css';

type Variant = 'draw' | 'loop' | 'static';

export default function MotionMark({
  variant = 'draw',
  className = '',
  onDone,
}: {
  variant?: Variant;
  className?: string;
  /** Called once when the "draw" variant has finished (not for the other variants). */
  onDone?: () => void;
}) {
  const rawId = useId();
  const maskId = `ht-trail-mask-${rawId.replace(/[^a-zA-Z0-9_-]/g, '')}`;
  const [animate, setAnimate] = useState(variant !== 'static');

  useEffect(() => {
    const reduce = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    if (reduce) setAnimate(false);

    if (reduce && variant === 'draw') onDone?.();
  }, [variant, onDone]);

  if (!animate) {
    return (
      <span className={`${styles.root} ${className}`} aria-hidden="true">
        <svg className={styles.svg} viewBox="0 0 64 64" focusable="false">
          <use className={styles.mark} href="/brand/generated/sprite.svg#mark" />
        </svg>
      </span>
    );
  }

  return (
    <span className={`${styles.root} ${styles[variant]} ${className}`} aria-hidden="true">
      <svg className={styles.svg} viewBox="0 0 64 64" focusable="false">
        <defs>
          <mask id={maskId} maskUnits="userSpaceOnUse" x="0" y="0" width="64" height="64">
            <path
              className={styles.trail}
              pathLength={1}
              d="M17 57 C20 49 30 46 39 42.5 C46 39.5 43 36 30 32"
              fill="none"
              stroke="#ffffff"
              strokeWidth={16}
              strokeLinecap={variant === 'loop' ? 'butt' : 'round'}
            />
          </mask>
        </defs>

        <g className={styles.strokes} fill="none" stroke="currentColor">
          {/* 1. The tapered perspective trail from mark.svg, progressively unmasked from foot to portal. */}
          <path
            d="M30 32c25 7 15 12 3 16-6 2-9 5-10 9H12c2-8 12-11 20-13 10-3 12-5-2-12Z"
            fill="currentColor"
            stroke="none"
            mask={`url(#${maskId})`}
          />
          {/* 2. The portal — exact pillars (x=8..16, x=48..56, y=30..57), feet (y=52..57), and arch (y=27, r=16..24). */}
          <path className={styles.pillar} pathLength={1} d="M12 57 V30" strokeWidth={8} strokeLinecap="butt" />
          <path className={styles.pillar} pathLength={1} d="M52 57 V30" strokeWidth={8} strokeLinecap="butt" />
          <path className={styles.foot} d="M5 54.5 H8" strokeWidth={5} strokeLinecap="butt" />
          <path className={styles.foot} d="M59 54.5 H56" strokeWidth={5} strokeLinecap="butt" />
          <path
            className={styles.arch}
            pathLength={1}
            d="M12 27 A20 20 0 0 1 52 27"
            strokeWidth={8}
            strokeLinecap="butt"
          />
          {/* 3. The sun — comes up into the opening of the arch. */}
          <circle className={styles.sun} cx={32} cy={21} r={3} fill="currentColor" stroke="none" />
        </g>

        {/* 4. The canonical sprite mark, cross-faded seamlessly at the end of the "draw" variant. */}
        {variant === 'draw' && <use onAnimationEnd={onDone} className={styles.mark} href="/brand/generated/sprite.svg#mark" />}
      </svg>
    </span>
  );
}
