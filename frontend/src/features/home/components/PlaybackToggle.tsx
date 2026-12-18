import Icon from '@/components/brand/Icon';

type Props = {
  paused: boolean;
  label: string;
  onToggle: () => void;
  className?: string;
};

export default function PlaybackToggle({ paused, label, onToggle, className = '' }: Props) {
  return (
    <button type="button" className={`playback-toggle ${className}`} aria-label={label} onClick={onToggle}>
      {paused ? <Icon name="play" size={18} /> : (
        <svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="currentColor">
          <path d="M6 4h4v16H6zm8 0h4v16h-4z" />
        </svg>
      )}
    </button>
  );
}
