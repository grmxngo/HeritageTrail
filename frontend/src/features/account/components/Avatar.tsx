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
  logout: 'M10 4H4v16h6m-1-8h12m-5-5 5 5-5 5',
  camera: 'M3 7h4l2-3h6l2 3h4v13H3zM16 13a4 4 0 1 1-8 0 4 4 0 1 1 8 0Z',
  down: 'm6 9 6 6 6-6',
  close: 'M6 6l12 12M6 18 18 6',
};

export function AccountIcon({ name }: { name: keyof typeof paths }) {
  return <svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="none"
    stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round"><path d={paths[name]} /></svg>;
}
