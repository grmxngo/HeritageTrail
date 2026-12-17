import { useEffect, useState, type PointerEvent, type RefObject } from 'react';

// Automatic media only runs while it can be seen. Manual controls remain
// available when the browser asks us to save data or reduce movement.
export function usePlayback(ref: RefObject<Element | null>) {
  const [hover, setHover] = useState(false);
  const [paused, setPaused] = useState(false);
  const [inView, setInView] = useState(false);
  const [allowed, setAllowed] = useState(false);

  useEffect(() => {
    const node = ref.current;
    if (!node || !('IntersectionObserver' in window)) return;
    const preference = matchMedia('(prefers-reduced-motion: reduce)');
    const network = (navigator as Navigator & { connection?: EventTarget & { saveData?: boolean } }).connection;
    let visible = false;
    function sync() {
      setInView(visible && !document.hidden);
      setAllowed(!preference.matches && !network?.saveData);
    }
    const observer = new IntersectionObserver(([entry]) => {
      visible = entry.intersectionRatio >= .4;
      sync();
    }, { threshold: [0, .4] });
    observer.observe(node);
    sync();
    document.addEventListener('visibilitychange', sync);
    preference.addEventListener('change', sync);
    network?.addEventListener('change', sync);
    return () => {
      observer.disconnect();
      document.removeEventListener('visibilitychange', sync);
      preference.removeEventListener('change', sync);
      network?.removeEventListener('change', sync);
    };
  }, [ref]);

  // Hover is temporary. Touch and keyboard interactions can stop playback indefinitely.
  const hoverEvents = {
    onPointerEnter(event: PointerEvent) { if (event.pointerType === 'mouse') setHover(true); },
    onPointerLeave() { setHover(false); },
  };
  const automatic = allowed && !paused;
  const running = automatic && inView && !hover;
  return { allowed, automatic, running, paused, setPaused, hover, hoverEvents };
}
