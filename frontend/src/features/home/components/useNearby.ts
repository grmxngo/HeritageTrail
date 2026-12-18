import { type RefObject, useEffect, useState } from 'react';

// Load each group once, shortly before it scrolls into view.
export function useNearby(ref: RefObject<Element | null>, initial = false) {
  const [nearby, setNearby] = useState(initial);

  useEffect(() => {
    if (nearby || !ref.current) return;
    if (!('IntersectionObserver' in window)) {
      setNearby(true);
      return;
    }
    const observer = new IntersectionObserver(([entry]) => {
      if (entry.isIntersecting) setNearby(true);
    }, { rootMargin: '480px 0px' });
    observer.observe(ref.current);
    return () => observer.disconnect();
  }, [nearby, ref]);

  return nearby;
}
