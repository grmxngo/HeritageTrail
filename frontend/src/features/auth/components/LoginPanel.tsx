'use client';
import styles from './AuthPanel.module.css';

import { useState } from 'react';
import { loginUser, type CurrentUser } from '@/lib/api';
import { cookieProblem, validateEmail, validateRequired } from '@/lib/validation';
import RequiredInput from '@/components/ui/RequiredInput';
import { useFormValidation } from '@/components/ui/useFormValidation';
import { FIELD_LIMITS } from '@/lib/field-limits';
import { isConsole, workspace } from '../lib/auth-return';

type LoginField = 'email' | 'password';

// resume and cancel are used where a form lost its session: draft names what the member was about to send.
type Props = { destination: string; draft?: 'invitation' | 'question'; resume?: (user: CurrentUser) => void; cancel?: () => void };

export default function LoginPanel({ destination, draft = 'invitation', resume, cancel }: Props) {
  const [error, setError] = useState('');
  const { ready, fieldErrors, clearField, validate } = useFormValidation<LoginField>();
  const [busy, setBusy] = useState(false);

  // Checks both fields, logs in, then opens the page the visitor came from.
  async function onSubmit(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = e.currentTarget;
    const data = new FormData(form);
    const email = String(data.get('email') || '');
    const password = String(data.get('password') || '');

    if (!validate(form, {
      email: () => validateEmail(email),
      password: () => validateRequired(password, 'Password'),
    })) return;
    const blocked = cookieProblem();
    if (blocked) return setError(blocked);

    setBusy(true);
    setError('');
    try {
      const user = await loginUser(email.trim(), password);
      if (resume) {
        resume(user);
        return;
      }
      // Keep an invitation or a programme in progress. A normal login opens the user's workspace.
      window.location.replace(destination === '/account' ? workspace(user.role).href : destination);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not log in.');
      setBusy(false);
    }
  }

  return (
    <div className={resume ? styles.inline : styles.panel}>
      {resume ? <p role="status" className={styles.intro}>Your session expired. Log in again to review your {draft}. Nothing was sent.</p>
        : <h1 className={styles.title}>Log in</h1>}
      {!resume && destination !== '/account' && !isConsole(destination) && (
        <p className={styles.intro}>Continue to {destination.endsWith('#share') ? 'your invitation' : destination.startsWith('/events/') ? 'the programme' : 'the site'} after login.</p>
      )}

      <noscript>Enable JavaScript to use this form.</noscript>

      <form method="post" onSubmit={onSubmit} noValidate className={styles.form}>
        {error ? <p role="alert" className="form-error">{error}{error.includes('contact page') && <> <a href="/contact">Contact us</a></>}</p> : null}
        <RequiredInput autoFocus={!!resume} name="email" label="Email"
          type="email" autoComplete="email" maxLength={FIELD_LIMITS.login.email}
          errorId="login-email-error" error={fieldErrors.email} onChange={() => clearField('email')} />
        <RequiredInput name="password" label="Password"
          type="password" autoComplete="current-password" maxLength={FIELD_LIMITS.login.password}
          errorId="login-password-error" error={fieldErrors.password} onChange={() => clearField('password')} />
        <button type="submit" className="btn" disabled={!ready || busy}>
          {busy ? 'Logging in…' : 'Log in'}
        </button>
      </form>

      {!resume && <p className={styles.alternate}><a href="/forgot-password">Forgot your password?</a></p>}
      {resume ? <button type="button" className="text-link" disabled={busy} onClick={cancel}>Cancel and discard {draft}</button>
        : <p className={styles.register}>No account yet? <a href={destination === '/account' || isConsole(destination) ? '/register' : '/register?next=' + encodeURIComponent(destination)}>Register</a>
          {destination.endsWith('#share') && <> · <a href={destination}>Cancel</a></>}
        </p>}
    </div>
  );
}
