'use client';
import styles from './AuthPanel.module.css';

import { useState } from 'react';
import { registerUser } from '@/lib/api';
import { cookieProblem, validateEmail, validatePassword, validateRequired } from '@/lib/validation';
import RequiredInput from '@/components/ui/RequiredInput';
import { useFormValidation } from '@/components/ui/useFormValidation';
import { FIELD_LIMITS } from '@/lib/field-limits';

type RegisterField = 'name' | 'email' | 'password' | 'occupation';

// Registration form. A new member is logged in at once and returns to the page they came from.
export default function RegistrationPanel({ destination }: { destination: string }) {
  const [error, setError] = useState('');
  const { ready, fieldErrors, clearField, validate } = useFormValidation<RegisterField>();
  const [busy, setBusy] = useState(false);

  // Sends the form to the API; a successful registration is already signed in and goes to the account page.
  async function onSubmit(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = e.currentTarget;
    const data = new FormData(form);
    const name = String(data.get('name') || '');
    const email = String(data.get('email') || '');
    const password = String(data.get('password') || '');

    const occupation = String(data.get('occupation') || '').trim();
    if (!validate(form, {
      name: () => validateRequired(name, 'Name'),
      email: () => validateEmail(email),
      password: () => validatePassword(password, 8),
      occupation: () => validateRequired(occupation, 'Occupation'),
    })) return;
    const blocked = cookieProblem();
    if (blocked) return setError(blocked);

    setBusy(true);
    setError('');
    try {
      await registerUser({
        name: name.trim(),
        email: email.trim(),
        password,
        occupation,
      });
      // Fetch the destination and navigation together with the new session cookie.
      window.location.replace(destination);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not create the account.');
      setBusy(false);
    }
  }

  return (
    <div className={styles.panel}>
      <h1 className={styles.title}>Register</h1>
      {destination !== '/account' && (
        <p className={styles.intro}>Continue to {destination.endsWith('#share') ? 'your invitation' : destination.startsWith('/events/') ? 'the programme' : 'the site'} after registration.</p>
      )}

      <noscript>Enable JavaScript to use this form.</noscript>

      <form method="post" onSubmit={onSubmit} noValidate className={styles.form}>
        {error ? <p role="alert" className="form-error">{error}</p> : null}

        <RequiredInput name="name" label="Name"
          autoComplete="name" maxLength={FIELD_LIMITS.register.name}
          errorId="reg-name-error" error={fieldErrors.name} onChange={() => clearField('name')} />
        <RequiredInput name="email" label="Email"
          type="email" autoComplete="email" maxLength={FIELD_LIMITS.register.email}
          errorId="reg-email-error" error={fieldErrors.email} onChange={() => clearField('email')} />
        <RequiredInput name="password" label="Password, 8 characters or more"
          type="password" autoComplete="new-password" minLength={8} maxLength={FIELD_LIMITS.register.password}
          errorId="reg-password-error" error={fieldErrors.password} onChange={() => clearField('password')} />

        <RequiredInput name="occupation" label="Occupation"
          list="occupations" autoComplete="organization-title" placeholder="Choose or type your occupation" maxLength={FIELD_LIMITS.register.occupation}
          errorId="reg-occupation-error" error={fieldErrors.occupation} onChange={() => clearField('occupation')} />
        <datalist id="occupations">
          {['Student', 'Teacher', 'Researcher', 'Architect', 'Tour guide', 'Curator'].map(role => (
            <option key={role} value={role} />
          ))}
        </datalist>

        <button type="submit" className="btn" disabled={!ready || busy}>
          {busy ? 'Creating account…' : 'Register'}
        </button>
      </form>

      <p className={styles.alternate}>Already a member? <a href={destination === '/account' ? '/login' : '/login?next=' + encodeURIComponent(destination)}>Log in</a>
        {destination.endsWith('#share') && <> · <a href={destination}>Cancel</a></>}
      </p>
    </div>
  );
}
