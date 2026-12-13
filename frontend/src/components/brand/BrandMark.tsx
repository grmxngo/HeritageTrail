// The static brand mark (stone portal, sun, trail) as a small inline SVG that references the shared sprite.
// Decorative by itself: the wordmark text next to it names the site.

export default function BrandMark({ className = '' }: { className?: string }) {
  return <svg className={className} width="48" height="48" viewBox="0 0 64 64" aria-hidden="true" focusable="false">
    <use href="/brand/generated/sprite.svg#mark" />
  </svg>;
}
