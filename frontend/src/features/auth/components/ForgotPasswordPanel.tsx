'use client';
import styles from './AuthPanel.module.css';

import { useEffect, useState } from 'react';
import { fetchContactInfo, requestPasswordLink } from '@/lib/api';
import { validateEmail } from '@/lib/validation';
import RequiredInput from '@/components/ui/RequiredInput';
import { useFormValidation } from '@/components/ui/useFormValidation';
import { FIELD_LIMITS } from '@/lib/field-limits';

// Form that asks for a link to choose a new password.
export default function ForgotPasswordPanel() {
  const [mailOff, setMailOff] = useState(false);
  useEffect(() => {
    fetchContactInfo().then(info => setMailOff(info.mailConfigured === false)).catch(() => {
      // The reset endpoint still checks availability if office details are missing.
    });
  }, []);
  const [error, setError] = useState('');
  const [sentTo, setSentTo] = useState('');
  const [busy, setBusy] = useState(false);
  const { ready, fieldErrors, clearField, validate } = useFormValidation<'email'>();

  async function onSubmit(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = e.currentTarget;
    const email = String(new FormData(form).get('email') || '').trim();
    setError('');
    if (!validate(form, { email: () => validateEmail(email) })) return;

    setBusy(true);
    try {
      await requestPasswordLink(email);
      setSentTo(email);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not send the link.');
    } finally {
      setBusy(false);
    }
  }

  // The text says "if", because the site never tells who has an account.
  if (mailOff && !sentTo) return (
    <div className={styles.panel}>
      <h1 className={styles.title}>Forgot your password?</h1>
      <p>Email is disabled. No reset link can be sent. Ask the person running this site to enable email, then reload this page.</p>
      <p className={styles.alternate}><a href="/login">Back to log in</a></p>
    </div>
  );

  if (sentTo) {
    return (
      <div className={styles.panel} role="status">
        <h1 className={styles.title}>Check your mail</h1>
        <p>If {sentTo} belongs to a member, check that inbox for a reset link. Each link works once for one hour. Use the newest one.</p>
        <p>Nothing after five minutes? Look in the spam folder or <button type="button" className="text-link" onClick={() => setSentTo('')}>try again</button>.</p>
        <p className={styles.alternate}><a href="/login">Back to log in</a></p>
      </div>
    );
  }

  return (
    <div className={styles.panel}>
      <h1 className={styles.title}>Forgot your password?</h1>
      <noscript>Enable JavaScript to use this form.</noscript>
      <form method="post" onSubmit={onSubmit} noValidate className={styles.form}>
        {error ? <p role="alert" className="form-error">{error}</p> : null}
        <RequiredInput name="email" label="Email"
          type="email" autoComplete="email" maxLength={FIELD_LIMITS.login.email}
          errorId="forgot-email-error" error={fieldErrors.email} onChange={() => clearField('email')} />
        <button type="submit" className="btn" disabled={!ready || busy}>{busy ? 'Sending…' : 'Send the link'}</button>
      </form>
      <p className={styles.alternate}><a href="/login">Back to log in</a></p>
    </div>
  );
}
