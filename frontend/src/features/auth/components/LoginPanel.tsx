'use client';
// Log-in: /login. Client component because it holds the form state and sends the request from the browser.
// `?next=/sites/petra` (added when a visitor was stopped at a sign-in prompt) sends the member back to that
// page afterwards; only known public routes are accepted for it (auth-return.ts).
import styles from './AuthPanel.module.css';

import { useState } from 'react';
import Link from 'next/link';
import { loginUser } from '@/lib/api';
import { validateEmail, validateRequired } from '@/lib/validation';
import { useFormValidation } from '@/components/ui/useFormValidation';
import { FIELD_LIMITS } from '@/lib/field-limits';

type LoginField = 'email' | 'password';

export default function LoginPanel({ destination }: { destination: string }) {
  const [error, setError] = useState('');
  const { fieldErrors, clearField, validate } = useFormValidation<LoginField>();
  const [busy, setBusy] = useState(false);

  async function onSubmit(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = e.currentTarget;
    const data = new FormData(form);
    const email = String(data.get('email') || '');
    const password = String(data.get('password') || '');

    if (!validate(form, {
      email: () => validateEmail(email),
      password: () => validateRequired(password, 'Password'),
    })) {
      setError('Please check the highlighted fields.');
      return;
    }

    setBusy(true);
    setError('');
    try {
      await loginUser(email.trim(), password);
      // safeReturnPath turns an unknown or foreign address into /account.
      // Fetch the destination and navigation together with the new session cookie.
      window.location.replace(destination);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not log in.');
      setBusy(false);
    }
  }

  return (
    <div className={styles.panel}>
      <h1 className={styles.title}>Log in</h1>
      {destination !== '/account' && (
        <p className={styles.intro}>Continue to {destination.startsWith('/events/') ? 'the programme' : 'the site'} after login.</p>
      )}

      <form onSubmit={onSubmit} noValidate className={styles.form}>
        {error ? <p role="alert" className="form-error">{error}</p> : null}
        <div>
          <label htmlFor="email" className="field-label">Email</label>
          <input
            id="email"
            name="email"
            type="email"
            autoComplete="email"
            maxLength={FIELD_LIMITS.login.email}
            required
            aria-invalid={fieldErrors.email ? 'true' : undefined}
            aria-describedby={fieldErrors.email ? 'login-email-error' : undefined}
            onChange={() => clearField('email')}
            className="field-control"
          />
          {fieldErrors.email ? <p id="login-email-error" className="field-error">{fieldErrors.email}</p> : null}
        </div>
        <div>
          <label htmlFor="password" className="field-label">Password</label>
          <input
            id="password"
            name="password"
            type="password"
            autoComplete="current-password"
            maxLength={FIELD_LIMITS.login.password}
            required
            aria-invalid={fieldErrors.password ? 'true' : undefined}
            aria-describedby={fieldErrors.password ? 'login-password-error' : undefined}
            onChange={() => clearField('password')}
            className="field-control"
          />
          {fieldErrors.password ? <p id="login-password-error" className="field-error">{fieldErrors.password}</p> : null}
        </div>
        <button type="submit" className="btn" disabled={busy}>
          {busy ? 'Signing in…' : 'Log in'}
        </button>
      </form>

      <p className={styles.alternate}>No account yet? <Link href={destination === '/account' ? '/register' : '/register?next=' + encodeURIComponent(destination)}>Register</Link></p>
    </div>
  );
}
