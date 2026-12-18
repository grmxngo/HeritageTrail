'use client';
// The "register interest" button on a programme page. "USER: can send the interest to take part in the upcoming
// programmes or heritage events." Client component because it holds the member's state and calls the API.
import styles from './InterestButton.module.css';

import { useEffect, useState } from 'react';
import { useRouter } from 'next/navigation';
import { fetchInterest, toggleInterest } from '@/lib/api';
import { isUnauthorized } from '@/lib/api/http';
import { untilStart } from '../lib/event-status';
import { signInUrl } from '@/features/auth/lib/auth-return';

export default function InterestButton({ slug, startDate }: { slug: string; startDate: string }) {
  const router = useRouter();
  // A null state requires a read before the next toggle.
  const [interested, setInterested] = useState<boolean | null>(null);
  const [check, setCheck] = useState(0);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  const [started, setStarted] = useState(false);

  useEffect(() => {
    let timer: ReturnType<typeof setTimeout>;
    function checkStart() {
      clearTimeout(timer);
      const remaining = untilStart(startDate);
      setStarted(remaining <= 0);
      if (remaining > 0) timer = setTimeout(checkStart, Math.min(remaining, 2_147_483_647));
    }
    checkStart();
    document.addEventListener('visibilitychange', checkStart);
    return () => {
      clearTimeout(timer);
      document.removeEventListener('visibilitychange', checkStart);
    };
  }, [startDate]);

  // On arrival, ask whether this member already registered interest.
  useEffect(() => {
    // `active` stops a late response for a previous programme from overwriting the current one.
    let active = true;
    setInterested(null);
    setError('');
    fetchInterest(slug)
      .then((result) => { if (active) setInterested(result.interested); })
      .catch((err) => {
        if (!active) return;
        if (isUnauthorized(err)) setInterested(false);
        else setError('Could not check your saved interest.');
      });
    return () => { active = false; };
  }, [slug, check]);

  // Interest is only possible for programmes that have not taken place yet: hide the control for past ones.
  if (started) return null;

  // The first click registers interest; the next one withdraws it (the API is a toggle).
  async function onToggle() {
    if (busy || interested === null) return;
    if (untilStart(startDate) <= 0) {
      setStarted(true);
      return;
    }
    setBusy(true);
    setError('');
    try {
      const result = await toggleInterest(slug);
      setInterested(result.interested);
    } catch (err) {
      if (isUnauthorized(err)) {
        router.push(signInUrl('/events/' + slug));
        return;
      }
      // The server may have applied the change before the response was lost.
      // A second POST could undo it, so offer a fresh GET instead.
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
        onClick={onToggle}
        disabled={busy || interested === null}
      >
        {interested === null ? 'Checking…' : interested ? 'Withdraw interest' : 'Register interest'}
      </button>
    </div>
  );
}
