'use client';
import styles from './InterestButton.module.css';

import { useEffect, useRef, useState, type ReactNode } from 'react';
import { useRouter } from 'next/navigation';
import { fetchInterest, setInterest, type InterestStatus } from '@/lib/api';
import { ApiError, isUnauthorized } from '@/lib/api/http';
import { untilStart } from '../lib/event-status';
import { signInUrl } from '@/features/auth/lib/auth-return';

interface Props {
  slug: string;
  startDate: string;
  closesAt: string;
  attendanceVersion: number;
  full: boolean;
  deadline?: ReactNode;
  onUpdate: (result: InterestStatus) => void;
}

export default function InterestButton({ slug, startDate, closesAt, attendanceVersion, onUpdate, full, deadline }: Props) {
  const router = useRouter();
  // A null state requires a read before the next change.
  const [interested, setInterested] = useState<boolean | null>(null);
  const [checkedIn, setCheckedIn] = useState(false);
  const writing = useRef(false);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  const [serverClosed, setServerClosed] = useState(false);
  const [closed, setClosed] = useState(false);

  useEffect(() => {
    let timer: ReturnType<typeof setTimeout>;
    function checkStart() {
      clearTimeout(timer);
      const remaining = untilStart(closesAt);
      setClosed(remaining <= 0);
      if (remaining > 0) timer = setTimeout(checkStart, Math.min(remaining, 2_147_483_647));
    }
    checkStart();
    document.addEventListener('visibilitychange', checkStart);
    return () => {
      clearTimeout(timer);
      document.removeEventListener('visibilitychange', checkStart);
    };
  }, [closesAt]);

  // Retry failed reads when the network comes back. A lost write still needs explicit confirmation.
  useEffect(() => {
    if (error !== 'Could not check your saved interest.') return;
    const retry = () => setError('');
    const timer = setTimeout(retry, 15000);
    window.addEventListener('online', retry);
    return () => {
      clearTimeout(timer);
      window.removeEventListener('online', retry);
    };
  }, [error]);

  // Poll visible pages only. Keep the current control usable during a background read.
  useEffect(() => {
    if (busy || error) return;
    let active = true;
    let reading = false;
    let timer: ReturnType<typeof setTimeout>;
    async function refresh() {
      if (document.hidden || reading || writing.current) return;
      clearTimeout(timer);
      reading = true;
      try {
        const result = await fetchInterest(slug);
        if (!active || writing.current) return;
        if ((result.attendanceVersion !== undefined && result.attendanceVersion !== attendanceVersion) ||
            (result.startDate && Date.parse(result.startDate) !== Date.parse(startDate)) ||
            (result.registrationClosesAt && Date.parse(result.registrationClosesAt) !== Date.parse(closesAt))) {
          setInterested(null);
          setError('The programme changed. Check the venue and schedule again.');
          router.refresh();
          return;
        }
        setServerClosed(result.registrationClosed === true);
        setInterested(result.interested);
        setCheckedIn(!!result.checkedIn);
        onUpdate(result);
        timer = setTimeout(refresh, 8000);
      } catch {
        if (!active || writing.current) return;
        setInterested(null);
        setError('Could not check your saved interest.');
      } finally {
        reading = false;
      }
    }
    void refresh();
    document.addEventListener('visibilitychange', refresh);
    return () => {
      active = false;
      clearTimeout(timer);
      document.removeEventListener('visibilitychange', refresh);
    };
  }, [slug, startDate, closesAt, attendanceVersion, router, busy, error, onUpdate]);

  // Send the action named on this button, even if another tab has already performed it.
  async function onChangeInterest() {
    if (busy || interested === null) return;
    if (untilStart(closesAt) <= 0) {
      setClosed(true);
      return;
    }
    writing.current = true;
    setBusy(true);
    setError('');
    try {
      const result = await setInterest(slug, !interested, startDate, closesAt, attendanceVersion);
      setInterested(result.interested);
      onUpdate(result);
    } catch (err) {
      if (isUnauthorized(err)) {
        router.push(signInUrl('/events/' + slug));
        return;
      }
      // The server may have applied the change before the response was lost.
      // Re-read before retrying. A rejected date or removed programme also needs new page data.
      if (err instanceof ApiError && (err.status === 400 || err.status === 404)) router.refresh();
      setInterested(null);
      setError(err instanceof Error && err.message ? err.message : 'Could not confirm the change.');
    } finally {
      writing.current = false;
      setBusy(false);
    }
  }

  if (interested === null && error) {
    return (
      <div className={styles.control}>
        <span className={styles.error} role="alert">{error}</span>
        <button type="button" className="btn btn-ghost" onClick={() => setError('')}>
          Check saved interest
        </button>
      </div>
    );
  }

  if (checkedIn) return <p className={styles.status} role="status">✓ You’re checked in</p>;
  if (closed || serverClosed) return (
    <p role="status" className={styles.status}>
      Registration closed.{interested === true && ' Your interest is saved.'}
    </p>
  );
  if (full && interested === false) return <p className={styles.status} role="status">Programme full</p>;

  return (
    <div className={styles.control}>
      {interested === true && (
        <span className={styles.status}>You’re registered</span>
      )}
      <button
        type="button"
        className={interested ? 'btn btn-ghost' : 'btn'}
        onClick={onChangeInterest}
        disabled={busy || interested === null}
      >
        {interested === null ? 'Checking…' : interested ? 'Withdraw interest' : 'Register interest'}
        {interested !== null && deadline}
      </button>
    </div>
  );
}
