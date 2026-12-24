'use client';
// Lets a list fade in after a filter has changed it. The first appearance is left to the page itself.
import { type ReactNode, useEffect, useRef } from 'react';
import { motionTiming, reducedMotion } from '@/lib/motion';

export default function FadeOnChange({ of, children }: { of: string; children: ReactNode }) {
  const box = useRef<HTMLDivElement>(null);
  const shown = useRef(of);
  useEffect(() => {
    if (shown.current === of) return;
    shown.current = of;
    if (box.current?.animate && !reducedMotion()) box.current.animate({ opacity: [0, 1] }, motionTiming(box.current, '--motion-slow'));
  }, [of]);
  return <div ref={box}>{children}</div>;
}
