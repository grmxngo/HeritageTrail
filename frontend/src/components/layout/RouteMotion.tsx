'use client';

// Reveals blocks with a staggered fade + 24px rise as they enter the viewport, and maintains
// the header scroll-progress variable on browsers without CSS scroll-driven animations.
import { useEffect, useRef } from 'react';
import { usePathname } from 'next/navigation';

export default function RouteMotion({ children }: { children: React.ReactNode }) {
  const root = useRef<HTMLDivElement>(null);
  const pathname = usePathname();
  const prevPath = useRef<string | null>(null);

  useEffect(() => {
    if (root.current) root.current.dataset.ready = 'true';
    const firstMount = prevPath.current === null;
    const changed = !firstMount && prevPath.current !== pathname;
    prevPath.current = pathname;
    if (!changed || !root.current) return;
    const preference = matchMedia('(prefers-reduced-motion: reduce)');
    if (preference.matches) return;
    const transition = root.current.animate(
      [
        { opacity: 0.08, transform: 'translateY(8px)' },
        { opacity: 1, transform: 'translateY(0)' },
      ],
      { duration: 220, easing: 'cubic-bezier(0.16, 1, 0.3, 1)' },
    );
    const stop = () => { if (preference.matches) transition.cancel(); };
    preference.addEventListener('change', stop);
    return () => { transition.cancel(); preference.removeEventListener('change', stop); };
  }, [pathname]);

  useEffect(() => {
    // The preference can change while the page is open, so it is read live rather than once.
    const preference = matchMedia('(prefers-reduced-motion: reduce)');
    const animations = new Set<Animation>();
    const observer = new IntersectionObserver(entries => {
      let batchIndex = 0;
      entries.forEach(entry => {
        if (!entry.isIntersecting) return;
        observer.unobserve(entry.target);
        if (preference.matches) return;
        const delay = Math.min(batchIndex * 55, 220);
        batchIndex += 1;
        const animation = entry.target.animate([
          { opacity: 0, transform: 'translateY(24px)' },
          { opacity: 1, transform: 'translateY(0)' },
        ], { duration: 700, delay, easing: 'cubic-bezier(.16,1,.3,1)', fill: 'both' });
        animations.add(animation);
        animation.onfinish = () => animations.delete(animation);
      });
    }, { threshold: 0.08 });
    // Each block is observed once: when it comes into view it is animated and then released.
    root.current?.querySelectorAll('[data-reveal], .site-card, .page-header, .gallery-item, [data-timeline-item]').forEach(element => observer.observe(element));
    // If the visitor switches to reduced motion mid-animation, running animations are cancelled.
    const stop = () => { if (preference.matches) animations.forEach(animation => animation.cancel()); };
    preference.addEventListener('change', stop);
    return () => { observer.disconnect(); animations.forEach(animation => animation.cancel()); preference.removeEventListener('change', stop); };
  }, [pathname, children]);

  // Fallback for browsers where CSS `animation-timeline: scroll()` is unsupported.
  useEffect(() => {
    if (typeof CSS !== 'undefined' && CSS.supports('animation-timeline', 'scroll()')) return;
    const preference = matchMedia('(prefers-reduced-motion: reduce)');
    let rafId = 0;
    const update = () => {
      rafId = 0;
      if (preference.matches) {
        document.documentElement.style.setProperty('--scroll-progress', '0');
        return;
      }
      const max = document.documentElement.scrollHeight - window.innerHeight;
      const progress = max > 0 ? Math.min(1, Math.max(0, window.scrollY / max)) : 0;
      document.documentElement.style.setProperty('--scroll-progress', progress.toFixed(4));
    };
    const onScroll = () => {
      if (!rafId) rafId = window.requestAnimationFrame(update);
    };
    update();
    window.addEventListener('scroll', onScroll, { passive: true });
    window.addEventListener('resize', onScroll, { passive: true });
    preference.addEventListener('change', update);
    return () => {
      if (rafId) window.cancelAnimationFrame(rafId);
      window.removeEventListener('scroll', onScroll);
      window.removeEventListener('resize', onScroll);
      preference.removeEventListener('change', update);
    };
  }, [pathname]);

  return <div ref={root} className="route-content">{children}</div>;
}
