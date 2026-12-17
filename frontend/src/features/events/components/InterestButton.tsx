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
  // null until the member's state has loaded; then true (interested) or false.
  const [interested, setInterested] = useState<boolean | null>(null);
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
    fetchInterest(slug)
      .then((result) => { if (active) setInterested(result.interested); })
      .catch((err) => {
        if (!active) return;
        // A visitor who is not signed in is simply "not interested"; other failures are shown.
        setInterested(false);
        if (!isUnauthorized(err)) setError('Could not check your saved interest. Please try again.');
      });
    return () => { active = false; };
  }, [slug]);

  // Interest is only possible for programmes that have not taken place yet: hide the control for past ones.
  if (started) return null;

  // The first click registers interest; the next one withdraws it (the API is a toggle).
  async function onToggle() {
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
      const message = err instanceof Error ? err.message : '';
      if (isUnauthorized(err)) {
        router.push(signInUrl('/events/' + slug));
        return;
      }
      setError(message || 'We couldn’t save that — please try again.');
    } finally {
      setBusy(false);
    }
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
      {error ? <span className={styles.error} role="alert">{error}</span> : null}
    </div>
  );
}
