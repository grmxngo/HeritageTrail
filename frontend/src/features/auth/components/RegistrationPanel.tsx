'use client';
// Registration: /register. "USER: Registering their account (need to enter few personal and professional data)".
// Client component because it holds the form state and sends the request from the browser.
import styles from './RegistrationPanel.module.css';

import { useState } from 'react';
import Link from 'next/link';
import { useRouter } from 'next/navigation';
import { registerUser } from '@/lib/api';
import {
  firstErrorKey,
  validateEmail,
  validateFields,
  validatePassword,
  validateRequired,
  type FieldErrors,
} from '@/lib/validation';
import { FIELD_LIMITS } from '@/lib/field-limits';

type RegisterField = 'name' | 'email' | 'password' | 'occupation';

export default function RegistrationPanel({ destination }: { destination: string }) {
  const router = useRouter();
  const [error, setError] = useState('');
  const [fieldErrors, setFieldErrors] = useState<FieldErrors<RegisterField>>({});
  const [busy, setBusy] = useState(false);

  function clearField(field: RegisterField) {
    if (fieldErrors[field]) setFieldErrors((prev) => ({ ...prev, [field]: undefined }));
  }

  // Sends the form to the API; a successful registration is already signed in and goes to the account page.
  async function onSubmit(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = e.currentTarget;
    const data = new FormData(form);
    const name = String(data.get('name') || '');
    const email = String(data.get('email') || '');
    const password = String(data.get('password') || '');

    const occupation = String(data.get('occupation') || '').trim();
    const nextErrors = validateFields<RegisterField>({
      name: () => validateRequired(name, 'Name'),
      email: () => validateEmail(email),
      password: () => validatePassword(password, 8),
      occupation: () => validateRequired(occupation, 'Occupation'),
    });
    const first = firstErrorKey(nextErrors);
    if (first) {
      setFieldErrors(nextErrors);
      setError('Please check the highlighted fields below.');
      form.querySelector<HTMLElement>(`[name="${first}"]`)?.focus();
      return;
    }

    setFieldErrors({});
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
      router.push(destination);
      router.refresh();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not create the account.');
      setBusy(false);
    }
  }

  return (
    <div className={styles.panel}>
      <p className="eyebrow">Members</p>
      <h1 className={styles.title}>Register</h1>
      <p className={`lede ${styles.intro}`}>
        Create an account to register interest in programmes, raise queries and invite friends by mail.
      </p>

      <form onSubmit={onSubmit} noValidate className={styles.form}>
        {error ? <p role="alert" className="form-error">{error}</p> : null}

        <div>
          <label htmlFor="name" className="field-label">Name</label>
          <input
            id="name"
            name="name"
            autoComplete="name"
            maxLength={FIELD_LIMITS.register.name}
            required
            aria-invalid={fieldErrors.name ? 'true' : undefined}
            aria-describedby={fieldErrors.name ? 'reg-name-error' : undefined}
            onChange={() => clearField('name')}
            className="field-control"
          />
          {fieldErrors.name ? <p id="reg-name-error" className="field-error">{fieldErrors.name}</p> : null}
        </div>
        <div>
          <label htmlFor="email" className="field-label">Email</label>
          <input
            id="email"
            name="email"
            type="email"
            autoComplete="email"
            maxLength={FIELD_LIMITS.register.email}
            required
            aria-invalid={fieldErrors.email ? 'true' : undefined}
            aria-describedby={fieldErrors.email ? 'reg-email-error' : undefined}
            onChange={() => clearField('email')}
            className="field-control"
          />
          {fieldErrors.email ? <p id="reg-email-error" className="field-error">{fieldErrors.email}</p> : null}
        </div>
        <div>
          <label htmlFor="password" className="field-label">Password (min 8 characters)</label>
          <input
            id="password"
            name="password"
            type="password"
            autoComplete="new-password"
            minLength={8}
            maxLength={FIELD_LIMITS.register.password}
            required
            aria-invalid={fieldErrors.password ? 'true' : undefined}
            aria-describedby={fieldErrors.password ? 'reg-password-error' : undefined}
            onChange={() => clearField('password')}
            className="field-control"
          />
          {fieldErrors.password ? <p id="reg-password-error" className="field-error">{fieldErrors.password}</p> : null}
        </div>

        <div>
          <label htmlFor="occupation" className="field-label">Occupation</label>
          <input
            id="occupation"
            name="occupation"
            list="occupations"
            autoComplete="organization-title"
            placeholder="Choose or type your occupation"
            maxLength={FIELD_LIMITS.register.occupation}
            required
            aria-invalid={fieldErrors.occupation ? 'true' : undefined}
            aria-describedby={fieldErrors.occupation ? 'reg-occupation-error' : undefined}
            onChange={() => clearField('occupation')}
            className="field-control"
          />
          <datalist id="occupations">
            {['Student', 'Teacher', 'Researcher', 'Architect', 'Tour guide', 'Curator'].map(role => (
              <option key={role} value={role} />
            ))}
          </datalist>
          {fieldErrors.occupation && <p id="reg-occupation-error" className="field-error">{fieldErrors.occupation}</p>}
        </div>

        <details className={styles.optional}>
          <summary>Additional details (optional)</summary>
          <div className={styles.optionalFields}>
            <div>
              <label htmlFor="phone" className="field-label">Phone (optional)</label>
              <input id="phone" name="phone" autoComplete="tel" maxLength={FIELD_LIMITS.register.phone} className="field-control" />
            </div>
            <div>
              <label htmlFor="address" className="field-label">Address (optional)</label>
              <input id="address" name="address" autoComplete="street-address" maxLength={FIELD_LIMITS.register.address} className="field-control" />
            </div>
            <div>
              <label htmlFor="organization" className="field-label">Organisation (optional)</label>
              <input id="organization" name="organization" autoComplete="organization" maxLength={FIELD_LIMITS.register.organization} className="field-control" />
            </div>
          </div>
        </details>

        <button type="submit" className="btn" disabled={busy}>
          {busy ? 'Creating account…' : 'Register'}
        </button>
      </form>

      <p className={styles.loginLink}>Already a member? <Link href={destination === '/account' ? '/login' : '/login?next=' + encodeURIComponent(destination)}>Log in</Link></p>
    </div>
  );
}
