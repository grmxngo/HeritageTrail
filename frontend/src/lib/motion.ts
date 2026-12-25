// Motion that is started by a script uses the same tokens (shared/brand/tokens.css) as the motion in the stylesheets.
type Token = '--motion-slow' | '--motion-slower' | '--motion-photo';

export const reducedMotion = () => matchMedia('(prefers-reduced-motion: reduce)').matches;

// A built stylesheet may write 480ms as .48s.
export function motionTiming(element: Element, token: Token) {
  const tokens = getComputedStyle(element);
  const value = tokens.getPropertyValue(token).trim();
  return {
    duration: (parseFloat(value) || 0) * (value.endsWith('ms') ? 1 : 1000),
    easing: tokens.getPropertyValue('--ease').trim() || 'ease',
  };
}
