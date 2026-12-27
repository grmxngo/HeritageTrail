'use client';
import styles from './InterestButton.module.css';

import { useEffect, useRef, useState } from 'react';
import { useRouter } from 'next/navigation';
import { fetchInterest, setInterest } from '@/lib/api';
import { ApiError, isUnauthorized } from '@/lib/api/http';
import { untilStart } from '../lib/event-status';
import { signInUrl } from '@/features/auth/lib/auth-return';

interface Props {
  programme: string;
  slug: string;
  startDate: string;
  closesAt: string;
  attendanceVersion: number;
  /** The programme is over: it has ended, or its coordinator has finished it. */
  over: boolean;
  /** Where and when to come, for a member who takes part. */
  meeting: string;
  /** Adds the programme to a calendar. */
  calendar: string;
}

export default function InterestButton({ programme, slug, startDate, closesAt, attendanceVersion, over, meeting, calendar }: Props) {
  const router = useRouter();
  const cancelDialog = useRef<HTMLDialogElement>(null);
  // A null state requires a read before the next change.
  const [interested, setInterested] = useState<boolean | null>(null);
  const [remaining, setRemaining] = useState<number>();
  const [checkedIn, setCheckedIn] = useState(false);
  const [staff, setStaff] = useState(false);
  const [coordinator, setCoordinator] = useState<string | null>(null);
  const writing = useRef(false);
  const [withdrawn, setWithdrawn] = useState(false);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  const [serverClosed, setServerClosed] = useState(false);
  const [closed, setClosed] = useState(over);

  useEffect(() => {
    let timer: ReturnType<typeof setTimeout>;
    function checkStart() {
      clearTimeout(timer);
      const remaining = untilStart(closesAt);
      setClosed(over || remaining <= 0);
      if (remaining > 0) timer = setTimeout(checkStart, Math.min(remaining, 2_147_483_647));
    }
    checkStart();
    document.addEventListener('visibilitychange', checkStart);
    return () => {
      clearTimeout(timer);
      document.removeEventListener('visibilitychange', checkStart);
    };
  }, [closesAt, over]);

  // Retry failed reads when the network comes back. A lost write still needs explicit confirmation.
  useEffect(() => {
    if (error !== 'Could not check your registration.') return;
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
        // The page groups its text by this, so it is read again.
        if (!over && result.finished) router.refresh();
        setServerClosed(result.registrationClosed === true);
        setRemaining(result.remaining);
        setInterested(result.interested);
        setCheckedIn(!!result.checkedIn);
        setStaff(!!result.staff);
        setCoordinator(result.coordinator ?? null);
        timer = setTimeout(refresh, 8000);
      } catch {
        if (!active || writing.current) return;
        setInterested(null);
        setError('Could not check your registration.');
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
  }, [slug, startDate, closesAt, attendanceVersion, over, router, busy, error]);

  // Send the action named on this button, even if another tab has already performed it.
  async function change(next: boolean) {
    if (busy) return;
    if (untilStart(closesAt) <= 0) {
      setClosed(true);
      return;
    }
    writing.current = true;
    setBusy(true);
    setError('');
    try {
      const result = await setInterest(slug, next, startDate, closesAt, attendanceVersion);
      setRemaining(result.remaining);
      setInterested(result.interested);
      setWithdrawn(!next && !result.interested);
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
          Check registration
        </button>
      </div>
    );
  }

  const instructions = meeting + (coordinator ? ` ${coordinator} will meet you there.` : '');
  if (checkedIn) return <p className={styles.control} role="status">{over ? 'You attended this programme.' : 'You are checked in.'}</p>;
  if (staff && !interested) return <p className={styles.control}><a className="text-link" href="/coordinator">Open your programmes</a></p>;
  if (closed || serverClosed) return (
    <p className={styles.control} role="status">
      Registration closed.{interested && !over && ' Your place is reserved. ' + instructions}
    </p>
  );

  return (
    <div className={styles.control}>
      {interested && <p role="status">Your place is reserved. {instructions}</p>}
      {!interested && withdrawn && <p role="status">Your registration is cancelled.</p>}
      {remaining !== undefined && <small aria-live="polite">{remaining === 0 ? 'Fully booked' : remaining === 1 ? '1 place left' : remaining + ' places left'}. Site admission may require a separate ticket.</small>}
      {interested && <dialog ref={cancelDialog} className={styles.confirm} aria-label="Cancel registration?">
        <h2>Cancel registration?</h2>
        <p>{programme}</p>
        <p>Someone else can take your place immediately.</p>
        <div className={styles.actions}>
          <button type="button" className="btn" onClick={() => cancelDialog.current?.close()}>Keep my place</button>
          <button type="button" className="btn btn-ghost" onClick={() => { cancelDialog.current?.close(); void change(false); }}>Confirm cancellation</button>
        </div>
      </dialog>}
      <div className={styles.actions}>
        <button type="button" className={interested ? 'btn btn-ghost' : 'btn'} onClick={() => interested ? cancelDialog.current?.showModal() : change(true)} disabled={busy || interested === null || (!interested && remaining === 0)}>
          {interested === null ? 'Checking…' : interested ? 'Cancel registration' : remaining === 0 ? 'Fully booked' : 'Reserve a place'}
        </button>
        <a className="text-link" href={calendar} target="_blank" rel="noopener noreferrer">Add to Google Calendar</a>
      </div>
    </div>
  );
}
