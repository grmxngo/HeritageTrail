'use client';
import styles from './InterestButton.module.css';

import { useEffect, useState } from 'react';
import { useRouter } from 'next/navigation';
import { fetchInterest, setInterest } from '@/lib/api';
import { ApiError, isUnauthorized } from '@/lib/api/http';
import { untilStart } from '../lib/event-status';
import { signInUrl } from '@/features/auth/lib/auth-return';

export default function InterestButton({ slug, startDate, closesAt, attendanceVersion }: { attendanceVersion: number; slug: string; startDate: string; closesAt: string }) {
  const router = useRouter();
  // A null state requires a read before the next change.
  const [interested, setInterested] = useState<boolean | null>(null);
  const [check, setCheck] = useState(0);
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

  // A second tab may have registered or withdrawn while this page was hidden.
  useEffect(() => {
    function recheck() {
      if (!document.hidden && !busy) setCheck(n => n + 1);
    }
    document.addEventListener('visibilitychange', recheck);
    return () => document.removeEventListener('visibilitychange', recheck);
  }, [busy]);

  // Read the saved choice and confirm that this page still shows the current time.
  useEffect(() => {
    // `active` stops a late response for a previous programme from overwriting the current one.
    let active = true;
    setInterested(null);
    setError('');
    fetchInterest(slug)
      .then(result => {
        if (!active) return;
        if ((result.attendanceVersion !== undefined && result.attendanceVersion !== attendanceVersion) ||
            (result.startDate && Date.parse(result.startDate) !== Date.parse(startDate)) ||
            (result.registrationClosesAt && Date.parse(result.registrationClosesAt) !== Date.parse(closesAt))) {
          setError('The programme changed. Check the venue and schedule again.');
          router.refresh();
          return;
        }
        setServerClosed(result.registrationClosed === true);
        setInterested(result.interested);
      })
      .catch((err) => {
        if (!active) return;
        if (isUnauthorized(err)) setInterested(false);
        else setError('Could not check your saved interest.');
      });
    return () => { active = false; };
  }, [slug, startDate, closesAt, attendanceVersion, check, router]);

  if (closed || serverClosed) return (
    <p role="status" className={styles.status}>
      Registration closed.{interested === true && ' Your interest is saved.'}
    </p>
  );

  // Send the action named on this button, even if another tab has already performed it.
  async function onChangeInterest() {
    if (busy || interested === null) return;
    if (untilStart(closesAt) <= 0) {
      setClosed(true);
      return;
    }
    setBusy(true);
    setError('');
    try {
      const result = await setInterest(slug, !interested, startDate, closesAt, attendanceVersion);
      setInterested(result.interested);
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
      setBusy(false);
    }
  }

  if (interested === null && error) {
    return (
      <div className={styles.control}>
        <span className={styles.error} role="alert">{error}</span>
        <button type="button" className="btn btn-ghost" onClick={() => setCheck(n => n + 1)}>
          Check saved interest
        </button>
      </div>
    );
  }

  return (
    <div className={styles.control}>
      {interested === true && (
        <span className={styles.status}>You have registered interest in this programme</span>
      )}
      <button
        type="button"
        className={interested ? 'btn btn-ghost' : 'btn'}
        onClick={onChangeInterest}
        disabled={busy || interested === null}
      >
        {interested === null ? 'Checking…' : interested ? 'Withdraw interest' : 'Register interest'}
      </button>
    </div>
  );
}
