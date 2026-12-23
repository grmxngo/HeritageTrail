'use client';

import Image from 'next/image';
import { useState } from 'react';
import type { CurrentUser } from '@/lib/api';
import styles from './AccountMenu.module.css';

type Identity = Pick<CurrentUser, 'name' | 'id' | 'hasAvatar' | 'profileVersion'>;

export default function Avatar({ user, size = 36 }: { user: Identity; size?: number }) {
  const [failed, setFailed] = useState('');
  const src = '/backend/api/v1/account/avatar/' + encodeURIComponent(user.id) + '?v=' + user.profileVersion;
  const words = user.name?.trim().split(/\s+/) ?? [];
  const letters = words.filter((_, i) => i === 0 || i === words.length - 1)
    .map(word => Array.from(word)[0]).join('').toUpperCase();
  return (
    <span className={styles.avatar} aria-hidden="true" style={{ width: size, height: size, fontSize: size * .36 }}>
      {user.hasAvatar && src !== failed
        ? <Image unoptimized src={src} alt="" width={size} height={size} onError={() => setFailed(src)} />
        : letters || '•'}
    </span>
  );
}

const paths = {
  person: 'M16 7a4 4 0 1 1-8 0 4 4 0 1 1 8 0ZM4 21v-2a6 6 0 0 1 6-6h4a6 6 0 0 1 6 6v2',
  calendar: 'M3 6h18v15H3zM7 3v5m10-5v5M3 11h18m-13 5h2',
  message: 'M4 4h16v13H9l-5 4zM8 9h8m-8 4h5',
  mail: 'M3 5h18v14H3zM3 6l9 7 9-7',
  logout: 'M10 4H4v16h6m-1-8h12m-5-5 5 5-5 5',
  camera: 'M3 7h4l2-3h6l2 3h4v13H3zM16 13a4 4 0 1 1-8 0 4 4 0 1 1 8 0Z',
  down: 'm6 9 6 6 6-6',
  edit: 'm4 16 12-12 4 4-12 12H4zm10-10 4 4',
  lock: 'M5 10h14v11H5zM8 10V7a4 4 0 1 1 8 0v3m-4 5v2',
  close: 'M6 6l12 12M6 18 18 6',
};

export function AccountIcon({ name }: { name: keyof typeof paths }) {
  return <svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="none"
    stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round"><path d={paths[name]} /></svg>;
}

export const sections = [
  ['profile', 'Personal details', 'person'],
  ['visits', 'My visits', 'calendar'],
  ['queries', 'Queries', 'message'],
  ['invitations', 'Invitations', 'mail'],
] as const;
