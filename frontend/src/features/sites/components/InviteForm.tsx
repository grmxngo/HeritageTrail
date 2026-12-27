'use client';

import { useSubmission } from '@/lib/useSubmission';

import { useEffect, useRef, useState } from 'react';
import { useRouter } from 'next/navigation';
import { fetchMe, inviteToSite, type CurrentUser } from '@/lib/api';
import { MAIL_DELIVERY } from '@/lib/domain-contracts';
import { ApiError, isUnauthorized } from '@/lib/api/http';
import { signInUrl } from '@/features/auth/lib/auth-return';
import LoginPanel from '@/features/auth/components/LoginPanel';
import { validateEmail } from '@/lib/validation';
import { FIELD_LIMITS } from '@/lib/field-limits';
import styles from './InviteForm.module.css';

type Session = 'checking' | 'guest' | 'member' | 'expired' | 'unavailable';

// Lets a member email a link to this guide to a friend.
export default function InviteForm({ slug, siteName, hasTicket }: { slug: string; siteName: string; hasTicket: boolean }) {
  const router = useRouter();
  const destination = '/sites/' + slug + '#share';
  const [session, setSession] = useState<Session>(hasTicket ? 'checking' : 'guest');
  const [attempt, setAttempt] = useState(0);
  const [email, setEmail] = useState('');
  const [notice, setNotice] = useState('');
  const submission = useSubmission();
  const [error, setError] = useState('');
  const [fieldError, setFieldError] = useState('');
  const [busy, setBusy] = useState(false);
  const owner = useRef('');
  const focusOnReturn = useRef(false);
  const sending = useRef(false);

  // The draft lives only in this component. Re-authentication may restore it for the
  // same account, but never dispatches an invitation or passes an address to a URL.
  function discard() {
    submission.complete();
    owner.current = '';
    setEmail('');
    setFieldError('');
    setNotice('');
    setError('');
  }

  // Remembers who is logged in. A draft is never shown to a different account.
  function identify(user: CurrentUser) {
    if (!user?.id) { setSession('unavailable'); return; }
    if (owner.current && user.id !== owner.current) {
      discard();
      setError('Account changed. The previous invitation was discarded.');
    }
    owner.current = user.id;
    setSession('member');
  }

  useEffect(() => {
    // Returning to a background tab or a restored page may mean a different account.
    function recheck() {
      if (!document.hidden && !sending.current && (session === 'guest' || session === 'member')) {
        setSession('checking');
        setAttempt(n => n + 1);
      }
    }

    // The Back button can bring back a stored copy of the page, so check the login again.
    function restored(event: PageTransitionEvent) { if (event.persisted) recheck(); }
    document.addEventListener('visibilitychange', recheck);
    window.addEventListener('pageshow', restored);
    return () => {
      document.removeEventListener('visibilitychange', recheck);
      window.removeEventListener('pageshow', restored);
    };
  }, [session]);

  useEffect(() => {
    let active = true;
    if (attempt === 0) focusOnReturn.current = window.location.hash === '#share';
    // Without a login cookie the first check could only answer "not signed in".
    if (attempt === 0 && !hasTicket) return;
    fetchMe().then(user => { if (active) identify(user); }).catch(err => {
      if (!active) return;
      if (!isUnauthorized(err)) setSession('unavailable');
      else if (owner.current && email) setSession('expired');
      else { discard(); setSession('guest'); }
    });
    return () => { active = false; };
  }, [attempt, hasTicket]);

  useEffect(() => {
    if (!focusOnReturn.current || session === 'checking') return;
    focusOnReturn.current = false;
    const section = document.getElementById('share');
    section?.scrollIntoView({ block: 'start', behavior: 'instant' });
    const target = section?.querySelector<HTMLElement>('input, a, button');
    // The keyboard goes on from here. The outline would look like an error to somebody with a mouse.
    target?.focus({ preventScroll: true, focusVisible: target.matches('input') } as FocusOptions);
  }, [session]);

  if (session === 'checking') return <p role="status">Checking sign-in…</p>;
  if (session === 'unavailable') return <div>
    <p role="alert">Could not check your account.</p>
    <button className="btn btn-ghost" onClick={() => { setSession('checking'); setAttempt(n => n + 1); }}>Try again</button>
  </div>;
  if (session === 'guest') return <a className="btn btn-ghost" href={signInUrl(destination)}>Log in to invite a friend</a>;
  if (session === 'expired') return <LoginPanel destination={destination} resume={user => {
    focusOnReturn.current = true;
    identify(user);
    router.refresh();
  }} cancel={() => {
    discard();
    focusOnReturn.current = true;
    setSession('guest');
    router.refresh();
  }} />;

  // Checks the address and sends one invitation.
  async function onSubmit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (sending.current || session !== 'member') return;
    setNotice('');
    setError('');
    const recipient = email.trim();
    const invalid = validateEmail(recipient);
    if (invalid) {
      setFieldError(invalid);
      event.currentTarget.querySelector('input')?.focus();
      return;
    }
    sending.current = true;
    setBusy(true);
    try {
      await inviteToSite(slug, recipient, owner.current, submission.key(slug, recipient, owner.current));
      submission.complete();
      setEmail('');
      setNotice('Invitation to explore ' + siteName + ' sent to ' + recipient + '. The mail server accepted it. Inbox delivery is not confirmed.');
    } catch (err) {
      // A recorded uncertain send stays blocked by the API for ten minutes.
      // A lost HTTP response must still reuse the original operation.
      if (err instanceof ApiError && (err.delivery === MAIL_DELIVERY.failed ||
          err.delivery === MAIL_DELIVERY.unconfirmed)) submission.complete();
      if (isUnauthorized(err)) {
        focusOnReturn.current = true;
        setSession('expired');
      } else if (err instanceof ApiError && err.status === 409) {
        discard();
        focusOnReturn.current = true;
        setError('Account changed. The previous invitation was discarded.');
        setSession('checking');
        setAttempt(n => n + 1);
        router.refresh();
      } else {
        setError(err instanceof ApiError && err.status === 0
          ? 'Delivery is uncertain. Check your account before trying again.'
          : err instanceof Error ? err.message : 'Could not send the invitation.');
      }
    } finally {
      sending.current = false;
      setBusy(false);
    }
  }

  return (
    <form onSubmit={onSubmit} method="post" noValidate className={styles.form}>
      <div className={styles.emailField}>
        <label htmlFor="invite-email" className="field-label">Friend’s email</label>
        <input id="invite-email" name="email" type="email" autoComplete="off" required readOnly={busy}
          maxLength={FIELD_LIMITS.siteInvite.email} value={email} placeholder="name@example.com"
          aria-invalid={fieldError ? 'true' : undefined}
          aria-describedby={fieldError ? 'invite-email-error' : undefined}
          onChange={event => { setEmail(event.target.value); setFieldError(''); setError(''); setNotice(''); }}
          className="field-control" />
      </div>
      <button type="submit" className="btn btn-ghost" disabled={busy}>
        {busy ? 'Sending…' : 'Send invitation'}
      </button>
      {fieldError && <p id="invite-email-error" role="alert" className={styles.error}>{fieldError}</p>}
      {notice && <p role="status" className={styles.notice}>{notice}</p>}
      {error && <p role="alert" className={styles.error}>{error}</p>}
    </form>
  );
}
