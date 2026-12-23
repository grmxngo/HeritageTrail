'use client';

import { useEffect, useRef, useState } from 'react';
import { usePathname } from 'next/navigation';
import { logoutUser, type CurrentUser } from '@/lib/api';
import { workspace } from '@/features/auth/lib/auth-return';
import Avatar, { AccountIcon, sections } from './Avatar';
import styles from './AccountMenu.module.css';

export default function AccountMenu({ user, onOpen }: { user: CurrentUser; onOpen: () => void }) {
  const [open, setOpen] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState(false);
  const trigger = useRef<HTMLButtonElement>(null);
  const root = useRef<HTMLDivElement>(null);
  const path = usePathname();
  const portal = workspace(user.role);
  useEffect(() => setOpen(false), [path]);
  useEffect(() => {
    if (!open) return;
    function dismiss(event: PointerEvent) {
      if (!root.current?.contains(event.target as Node)) setOpen(false);
    }
    document.addEventListener('pointerdown', dismiss);
    return () => document.removeEventListener('pointerdown', dismiss);
  }, [open]);

  async function logout() {
    setBusy(true);
    try {
      await logoutUser();
      window.location.replace('/');
    } catch {
      setBusy(false);
      setError(true);
    }
  }

  return (
    <div className={styles.root} ref={root}
      onBlur={e => { if (e.relatedTarget && !e.currentTarget.contains(e.relatedTarget)) setOpen(false); }}
      onKeyDown={e => {
        if (open && e.key === 'Escape') {
          setOpen(false);
          trigger.current?.focus();
        }
      }}>
      <button type="button" ref={trigger} className={styles.trigger} aria-expanded={open}
        aria-controls="member-menu" aria-label="Account menu" onClick={() => { onOpen(); setOpen(!open); }}>
        <Avatar user={user} /><AccountIcon name="down" />
      </button>
      <div className={styles.panel} id="member-menu" hidden={!open}>
        <div className={styles.who}>
          <Avatar user={user} size={42} />
          <div><strong>{user.name}</strong><small>{user.email}</small></div>
        </div>
        {user.role !== 'user' && <a href={portal.href}>{portal.label} →</a>}
        {sections.map(([id, label, icon]) => <a key={id} href={'/account#' + id}
          onClick={() => setOpen(false)}><AccountIcon name={icon} />{label}</a>)}
        <button type="button" disabled={busy} onClick={logout}><AccountIcon name="logout" />{busy ? 'Signing out…' : 'Log out'}</button>
        {error && <p role="alert">Could not log out. Please retry.</p>}
      </div>
    </div>
  );
}
