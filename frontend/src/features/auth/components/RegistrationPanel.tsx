'use client';
import styles from './AuthPanel.module.css';

import { useState } from 'react';
import Link from 'next/link';
import { registerUser } from '@/lib/api';
import { validateEmail, validatePassword, validateRequired } from '@/lib/validation';
import RequiredInput from '@/components/ui/RequiredInput';
import { useFormValidation } from '@/components/ui/useFormValidation';
import { FIELD_LIMITS } from '@/lib/field-limits';

type RegisterField = 'name' | 'email' | 'password' | 'occupation';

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
    })) {
      setError('Please check the highlighted fields below.');
      return;
    }

    setBusy(true);
    setError('');
    try {
      await registerUser({
        name: name.trim(),
        email: email.trim(),
        password,
        occupation,
        // Optional fields become undefined when left blank, so the account stores no empty strings.
        phone: String(data.get('phone') || '').trim() || undefined,
        address: String(data.get('address') || '').trim() || undefined,
        organization: String(data.get('organization') || '').trim() || undefined,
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
        <RequiredInput name="password" label="Password (min 8 characters)"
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

        <details className={styles.optional}>
          <summary>Additional details (optional)</summary>
          <div className={styles.optionalFields}>
            <div>
              <label htmlFor="phone" className="field-label">Phone</label>
              <input id="phone" name="phone" autoComplete="tel" maxLength={FIELD_LIMITS.register.phone} className="field-control" />
            </div>
            <div>
              <label htmlFor="address" className="field-label">Address</label>
              <input id="address" name="address" autoComplete="street-address" maxLength={FIELD_LIMITS.register.address} className="field-control" />
            </div>
            <div>
              <label htmlFor="organization" className="field-label">Organisation</label>
              <input id="organization" name="organization" autoComplete="organization" maxLength={FIELD_LIMITS.register.organization} className="field-control" />
            </div>
          </div>
        </details>

        <button type="submit" className="btn" disabled={!ready || busy}>
          {busy ? 'Creating account…' : 'Register'}
        </button>
      </form>

      <p className={styles.alternate}>Already a member? <Link href={destination === '/account' ? '/login' : '/login?next=' + encodeURIComponent(destination)}>Log in</Link>
        {destination.endsWith('#share') && <> · <a href={destination}>Cancel</a></>}
      </p>
    </div>
  );
}
