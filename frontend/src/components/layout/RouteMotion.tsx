'use client';

// Reveal photographs once. Keep text, focus outlines and controls in place.
import { Suspense, useEffect, useRef } from 'react';
import { usePathname } from 'next/navigation';
import RouteLoading from './RouteLoading';

export default function RouteMotion({ children }: { children: React.ReactNode }) {
  // A new path needs its own fallback so a pending page can replace the previous one.
  // Mount the image observers only once the destination has rendered.
  const pathname = usePathname();
  return (
    <Suspense key={pathname} fallback={<RouteLoading />}>
      <RouteContent>{children}</RouteContent>
    </Suspense>
  );
}

function RouteContent({ children }: { children: React.ReactNode }) {
  const root = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!root.current) return;
    root.current.dataset.ready = 'true';
    const preference = matchMedia('(prefers-reduced-motion: reduce)');
    if (!('IntersectionObserver' in window)) return;
    const animations = new Set<Animation>();
    const observer = new IntersectionObserver(entries => {
      let n = 0;
      for (const { target, isIntersecting } of entries) {
        if (!isIntersecting) continue;
        observer.unobserve(target);
        if (preference.matches || target.closest(':focus-within')) continue;
        const animation = target.animate(
          [{ clipPath: 'inset(0 0 22% 0)', opacity: .65 }, { clipPath: 'inset(0)', opacity: 1 }],
          { duration: 580, delay: Math.min(n++, 2) * 65, easing: 'cubic-bezier(.16,1,.3,1)', fill: 'backwards' },
        );
        animations.add(animation);
        animation.onfinish = () => animations.delete(animation);
      }
    }, { threshold: .05 });
    root.current.querySelectorAll('[data-reveal], .card-media, .gallery-item button img')
      .forEach(element => observer.observe(element));
    const stop = () => {
      animations.forEach(animation => animation.cancel());
      animations.clear();
    };
    preference.addEventListener('change', stop);
    return () => {
      observer.disconnect();
      stop();
      preference.removeEventListener('change', stop);
    };
  }, [children]);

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
  }, []);

  return <div ref={root} className="route-content">{children}</div>;
}
