'use client';

import { useRef, useState } from 'react';
import { useRouter } from 'next/navigation';
import RequiredInput from '@/components/ui/RequiredInput';
import { useFormValidation } from '@/components/ui/useFormValidation';
import { changePassword, updateProfile, type AccountData } from '@/lib/api';
import { isUnauthorized } from '@/lib/api/http';
import { FIELD_LIMITS } from '@/lib/field-limits';
import { validatePassword, validateRequired } from '@/lib/validation';
import styles from './AccountSettings.module.css';

type Profile = AccountData['profile'];
type Props = { profile: Profile; onSaved: () => Promise<void> };
const limits = FIELD_LIMITS.register;
const optionalFields = [
  ['organization', 'Organisation', 'organization'],
  ['phone', 'Phone', 'tel'],
  ['address', 'Address', 'street-address'],
] as const;

export default function AccountSettings({ profile, onSaved }: Props) {
  // Bind each draft to the account and version seen when editing began.
  const [draft, setDraft] = useState<{ kind: 'profile' | 'password'; original: Profile }>();
  const [notice, setNotice] = useState('');
  const opener = useRef<HTMLButtonElement | null>(null);

  function close(message = '') {
    setDraft(undefined);
    setNotice(message);
    requestAnimationFrame(() => opener.current?.focus());
  }

  return (
    <div className={styles.settings}>
      {(['profile', 'password'] as const).map(kind => (
        <div key={kind}>
          <button type="button" className={styles.toggle} aria-expanded={draft?.kind === kind}
            aria-disabled={!!draft}
            onClick={event => {
              if (draft) return;
              opener.current = event.currentTarget;
              setNotice('');
              setDraft({ kind, original: profile });
            }}>
            {kind === 'profile' ? 'Edit personal details' : 'Change password'}
            {!draft && <span aria-hidden="true">+</span>}
          </button>
          {draft?.kind === kind && <SettingsForm profile={draft.original} onSaved={onSaved}
            password={kind === 'password'} close={close} />}
        </div>
      ))}
      {notice && <p role="status" className="form-notice">{notice}</p>}
    </div>
  );
}

function SettingsForm({ profile, onSaved, password, close }: Props & {
  password: boolean; close: (message?: string) => void;
}) {
  const router = useRouter();
  const { ready, validate, fieldErrors, clearField } = useFormValidation<string>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');

  async function submit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (busy) return;
    const form = event.currentTarget;
    const data = new FormData(form);
    const value = (field: string) => String(data.get(field) ?? '');
    const expectedEmail = profile.email;
    setError('');
    try {
      if (password) {
        const currentPassword = value('currentPassword');
        const newPassword = value('newPassword');
        if (!validate(form, {
          currentPassword: () => validateRequired(currentPassword, 'Current password'),
          newPassword: () => validateRequired(newPassword, 'New password') || validatePassword(newPassword, 8)
            || (currentPassword === newPassword ? 'Choose a different password.' : undefined),
          confirmPassword: () => value('confirmPassword') !== newPassword ? 'The passwords do not match.' : undefined,
        })) return;
        setBusy(true);
        await changePassword({ currentPassword, newPassword, expectedEmail });
        form.reset();
        close('Password changed. Your other sessions have been signed out.');
      } else {
        const name = value('name').trim();
        const occupation = value('occupation').trim();
        if (!validate(form, {
          name: () => validateRequired(name, 'Name'),
          occupation: () => validateRequired(occupation, 'Occupation'),
        })) return;
        setBusy(true);
        await updateProfile({
          name, occupation, expectedEmail, profileVersion: profile.profileVersion,
          organization: value('organization').trim(), phone: value('phone').trim(), address: value('address').trim(),
        });
        await onSaved();
        close('Personal details saved.');
      }
    } catch (err) {
      if (isUnauthorized(err)) router.replace('/login');
      else setError(err instanceof Error ? err.message : 'Could not save your changes.');
    } finally {
      setBusy(false);
    }
  }

  function required(name: string) {
    return { name, readOnly: busy, errorId: name + '-error', error: fieldErrors[name], onChange: () => clearField(name) };
  }

  return (
    <form className={styles.form} method="post" onSubmit={submit} noValidate>
      {password ? <>
        <p className={styles.hint}>Use at least 8 characters. Changing your password signs you out on other devices.</p>
        <input type="hidden" name="username" autoComplete="username" value={profile.email} />
        <RequiredInput {...required('currentPassword')} label="Current password" type="password"
          autoComplete="current-password" maxLength={FIELD_LIMITS.login.password} />
        <RequiredInput {...required('newPassword')} label="New password" type="password"
          autoComplete="new-password" minLength={8} maxLength={limits.password} />
        <RequiredInput {...required('confirmPassword')} label="Confirm new password" type="password"
          autoComplete="new-password" minLength={8} maxLength={limits.password} />
      </> : <>
        <RequiredInput {...required('name')} label="Name" autoComplete="name"
          defaultValue={profile.name} maxLength={limits.name} />
        <RequiredInput {...required('occupation')} label="Occupation" autoComplete="organization-title"
          defaultValue={profile.occupation ?? ''} maxLength={limits.occupation} />
        {optionalFields.map(([name, label, autoComplete]) => (
          <div key={name}>
            <label className="field-label" htmlFor={name}>{label} (optional)</label>
            <input className="field-control" id={name} name={name} autoComplete={autoComplete}
              type={name === 'phone' ? 'tel' : 'text'} defaultValue={profile[name] ?? ''}
              maxLength={limits[name]} readOnly={busy} />
          </div>
        ))}
      </>}
      {error && <p role="alert" className="form-error">{error}</p>}
      <div className={styles.actions}>
        <button type="submit" className="btn" disabled={!ready || busy}>
          {busy ? 'Saving…' : password ? 'Update password' : 'Save changes'}
        </button>
        <button type="button" className="btn btn-ghost" disabled={busy} onClick={() => close()}>Cancel</button>
      </div>
    </form>
  );
}
