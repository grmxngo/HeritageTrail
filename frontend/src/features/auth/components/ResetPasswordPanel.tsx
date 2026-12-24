'use client';
import styles from './AuthPanel.module.css';

import { useEffect, useState } from 'react';
import { resetPassword } from '@/lib/api';
import { validatePassword } from '@/lib/validation';
import RequiredInput from '@/components/ui/RequiredInput';
import { useFormValidation } from '@/components/ui/useFormValidation';
import { FIELD_LIMITS } from '@/lib/field-limits';

// Form behind the link in a "forgot password" mail.
export default function ResetPasswordPanel() {
  const [code, setCode] = useState<string>();
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const { ready, fieldErrors, clearField, validate } = useFormValidation<'password'>();

  // Read the code once, then take it out of the address bar and the browser history.
  useEffect(() => {
    const found = window.location.hash.slice(1);
    if (found) window.history.replaceState(null, '', window.location.pathname);
    setCode(previous => previous || found);
  }, []);

  async function onSubmit(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = e.currentTarget;
    const password = String(new FormData(form).get('password') || '');
    setError('');
    if (!validate(form, { password: () => validatePassword(password) })) return;

    setBusy(true);
    try {
      await resetPassword(code || '', password);
      // The member is signed in now. A full load brings the navigation up to date.
      window.location.replace('/account');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save the new password.');
      setBusy(false);
    }
  }

  if (code === '') {
    return (
      <div className={styles.panel}>
        <h1 className={styles.title}>This link is not complete</h1>
        <p>Open the link from your mail again, or <a href="/forgot-password">ask for a new one</a>.</p>
      </div>
    );
  }

  return (
    <div className={styles.panel}>
      <h1 className={styles.title}>Choose a new password</h1>
      <noscript>Enable JavaScript to use this form.</noscript>
      <form method="post" onSubmit={onSubmit} noValidate className={styles.form}>
        {error ? <p role="alert" className="form-error">{error} <a href="/forgot-password">Send a new link</a></p> : null}
        <RequiredInput name="password" label="New password, 8 characters or more"
          type="password" autoComplete="new-password" maxLength={FIELD_LIMITS.register.password}
          errorId="reset-password-error" error={fieldErrors.password} onChange={() => clearField('password')} />
        <button type="submit" className="btn" disabled={!ready || busy}>{busy ? 'Saving…' : 'Save password'}</button>
      </form>
    </div>
  );
}
