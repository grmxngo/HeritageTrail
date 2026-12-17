'use client';
// The "invite a friend" form on a site page. "USER: can send mail to invite other friends to explore the
// heritage site." Client component because it holds the form state and sends the request from the browser.
import styles from './InviteForm.module.css';

import { useState } from 'react';
import { useRouter } from 'next/navigation';
import { inviteToSite } from '@/lib/api';
import { isUnauthorized } from '@/lib/api/http';
import { signInUrl } from '@/features/auth/lib/auth-return';
import { validateEmail } from '@/lib/validation';
import { FIELD_LIMITS } from '@/lib/field-limits';
import { MAIL_DELIVERY } from '@/lib/domain-contracts';

export default function InviteForm({ slug, siteName }: { slug: string; siteName: string }) {
  const router = useRouter();
  const [notice, setNotice] = useState('');
  const [error, setError] = useState('');
  const [fieldError, setFieldError] = useState('');
  const [busy, setBusy] = useState(false);

  async function onSubmit(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = e.currentTarget;
    const email = String(new FormData(form).get('email') || '');
    const emailError = validateEmail(email);
    if (emailError) {
      setFieldError(emailError);
      setNotice('');
      form.querySelector<HTMLElement>('[name="email"]')?.focus();
      return;
    }

    setFieldError('');
    setBusy(true);
    setError('');
    setNotice('');
    try {
      // The API answers with what the mail sender did: "accepted-by-mail-server" or "saved-to-outbox".
      const cleanEmail = email.trim();
      const result = await inviteToSite(slug, cleanEmail);
      form.reset();
      setNotice(result.delivery === MAIL_DELIVERY.accepted
        ? `Invitation to explore ${siteName} accepted for sending to ${cleanEmail}.`
        : `Invitation to explore ${siteName} saved locally for ${cleanEmail}. No email was sent.`);
    } catch (err) {
      const message = err instanceof Error ? err.message : '';
      // Not signed in: go to the login page and come back to this site afterwards.
      if (isUnauthorized(err)) {
        router.push(signInUrl('/sites/' + slug));
        return;
      }
      setError(message || 'Could not send the invitation.');
    } finally {
      setBusy(false);
    }
  }

  return (
    <form onSubmit={onSubmit} noValidate className={styles.form}>
      <div className={styles.emailField}>
        <label htmlFor="invite-email" className="field-label">Friend’s email</label>
        <input
          id="invite-email"
          name="email"
          type="email"
          maxLength={FIELD_LIMITS.siteInvite.email}
          required
          placeholder="name@example.com"
          aria-invalid={fieldError ? 'true' : undefined}
          aria-describedby={fieldError ? 'invite-email-error' : undefined}
          onChange={() => { if (fieldError) setFieldError(''); }}
          className="field-control"
        />
      </div>
      <button type="submit" className="btn btn-ghost" disabled={busy}>
        {busy ? 'Sending…' : 'Send invitation'}
      </button>
      {fieldError ? <p id="invite-email-error" role="alert" className={styles.error}>{fieldError}</p> : null}
      {notice ? <p role="status" className={styles.notice}>{notice}</p> : null}
      {error ? <p role="alert" className={styles.error}>{error}</p> : null}
    </form>
  );
}
