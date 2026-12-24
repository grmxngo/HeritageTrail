// Brand icons from the shared sprite (shared/brand/generated/sprite.svg), one symbol per icon name.

type IconName = 'search' | 'close' | 'menu' | 'play';

export default function Icon({ name, className = '', size = 24 }: { name: IconName; className?: string; size?: number }) {
  return <svg width={size} height={size} viewBox="0 0 24 24" className={`icon ${className}`} aria-hidden="true" focusable="false"><use href={`/brand/generated/sprite.svg#${name}`} /></svg>;
}
