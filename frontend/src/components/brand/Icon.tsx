// Brand icons from the shared sprite (shared/brand/generated/sprite.svg), one symbol per icon name.
// categoryIcon maps a category name of the brief to its drawing; an unknown name gets the map pin.

type IconName = 'temple' | 'fort' | 'palace' | 'museum' | 'monument' | 'pin' | 'search' | 'close' | 'menu' | 'play';

export function categoryIcon(category: string): IconName {
  const names: Record<string, IconName> = { Temples: 'temple', Forts: 'fort', Palaces: 'palace', Museums: 'museum', Monuments: 'monument' };
  return names[category] ?? 'pin';
}

export default function Icon({ name, className = '', size = 24 }: { name: IconName; className?: string; size?: number }) {
  return <svg width={size} height={size} viewBox="0 0 24 24" className={`icon ${className}`} aria-hidden="true" focusable="false"><use href={`/brand/generated/sprite.svg#${name}`} /></svg>;
}
