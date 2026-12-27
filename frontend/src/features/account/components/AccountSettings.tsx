'use client';

import { useEffect, useState } from 'react';
import { useRouter } from 'next/navigation';
import RequiredInput from '@/components/ui/RequiredInput';
import { useFormValidation } from '@/components/ui/useFormValidation';
import { changePassword, saveAvatar, updateProfile, type AccountData } from '@/lib/api';
import { isUnauthorized } from '@/lib/api/http';
import { FIELD_LIMITS } from '@/lib/field-limits';
import { validatePassword, validateRequired } from '@/lib/validation';
import VerifyEmailForm from './VerifyEmailForm';
import EmailChangeForm from './EmailChangeForm';
import AccountDialog from './AccountDialog';
import Avatar, { AccountIcon } from './Avatar';
import styles from './AccountSettings.module.css';

type Profile = AccountData['profile'];
type Props = { profile: Profile; onSaved: () => Promise<void> };
const limits = FIELD_LIMITS.register;
const optionalFields = [
  ['organization', 'Organisation', 'organization'],
  ['phone', 'Phone', 'tel'],
  ['address', 'Address', 'street-address'],
] as const;

const titles = { verify: 'Verify email', email: 'Change email', profile: 'Edit details', password: 'Change password', photo: 'Profile photo' };
type Editor = keyof typeof titles;

export default function AccountSettings({ profile, onSaved }: Props) {
  const [draft, setDraft] = useState<{ kind: Editor; original: Profile }>();
  const [notice, setNotice] = useState('');
  const router = useRouter();

  function open(kind: Editor) {
    setNotice('');
    // Keep the revision the user saw, including across background account refreshes.
    setDraft({ kind, original: profile });
  }
  function close(message = '') {
    setDraft(undefined);
    setNotice(message);
    if (message) router.refresh();
  }
  return (
    <header className={styles.head}>
      <div className={styles.identity}>
        <button type="button" className={styles.camera} onClick={() => open('photo')}
          title="Change profile photo" aria-label="Change profile photo" aria-haspopup="dialog">
          <Avatar user={profile} size={76} /><span><AccountIcon name="camera" /></span>
        </button>
        <div>
          <h1>{profile.name}</h1>
          <p>{profile.email}</p>
          {profile.canChangeEmail && (profile.emailVerified
            ? <span className={styles.verified}>Verified email</span>
            : <button className={styles.verify} type="button" aria-haspopup="dialog" onClick={() => open('verify')}>Verify email</button>)}
        </div>
      </div>
      <div className={styles.settings}>
        {(['profile', 'password', 'email'] as const).map(kind => kind === 'email' && !profile.canChangeEmail ? null :
          <button type="button" className="btn btn-ghost" key={kind} aria-haspopup="dialog" onClick={() => open(kind)}>
            {titles[kind]}
          </button>)}
      </div>
      {notice && <p role="status" className="form-notice">{notice}</p>}
      <AccountDialog title={draft ? titles[draft.kind] : ''} open={!!draft} onClose={() => close()}>
        {draft?.kind === 'verify' ? <VerifyEmailForm email={draft.original.email} onSaved={onSaved} close={close} /> :
          draft?.kind === 'email' ? <EmailChangeForm email={draft.original.email} close={close} /> : draft && <SettingsForm profile={draft.original} onSaved={onSaved} kind={draft.kind} close={close} />}
      </AccountDialog>
    </header>
  );
}

function SettingsForm({ profile, onSaved, kind, close }: Props & {
  kind: Editor; close: (message?: string) => void;
}) {
  const password = kind === 'password';
  const [photo, setPhoto] = useState<File>();
  const [preview, setPreview] = useState('');
  const [removing, setRemoving] = useState(false);
  useEffect(() => {
    if (!photo) return;
    const reader = new FileReader();
    const image = new Image();
    reader.onload = () => { image.src = String(reader.result); };
    image.onload = () => setPreview(image.src);
    image.onerror = () => setError('This file is not a readable image.');
    reader.onerror = () => setError('Could not open this file.');
    reader.readAsDataURL(photo);
    return () => { reader.abort(); image.onload = image.onerror = null; };
  }, [photo]);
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
      if (kind === 'photo') {
        if (!removing && (!photo || !preview)) return;
        setBusy(true);
        await saveAvatar(profile, removing ? null : photo!);
        await onSaved();
        close(removing ? 'Profile photo removed.' : 'Profile photo updated.');
      } else if (password) {
        const currentPassword = value('currentPassword');
        const newPassword = value('newPassword');
        if (!validate(form, {
          currentPassword: () => validateRequired(currentPassword, 'Current password'),
          newPassword: () => validateRequired(newPassword, 'New password') || validatePassword(newPassword, 8)
            || (currentPassword === newPassword ? 'Choose a different password.' : undefined),
        })) return;
        setBusy(true);
        await changePassword({ currentPassword, newPassword, expectedEmail });
        form.reset();
        close('Password changed. Your other devices are logged out.');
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
        close('Your details are saved.');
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
    <form className={styles.form} method="post" onSubmit={submit} noValidate aria-busy={busy}>
      {kind === 'photo' ? <>
        <div className={styles.preview}>
          {preview && !removing
            ? <span role="img" aria-label="Profile photo preview" style={{ backgroundImage: 'url(' + preview + ')' }} />
            : <Avatar user={removing ? { ...profile, hasAvatar: false } : profile} size={128} />}
        </div>
        {removing ? <p>Remove your photo and show initials instead?</p> : <>
          <label className="field-label" htmlFor="avatar">Choose a photo</label>
          <input id="avatar" type="file" accept="image/jpeg,image/png,image/webp" disabled={busy}
            onChange={event => {
              const file = event.target.files?.[0];
              setPreview('');
              setPhoto(undefined);
              setError('');
              if (!file) return;
              if (!['image/jpeg', 'image/png', 'image/webp'].includes(file.type) || !file.size || file.size > 5 * 1024 * 1024)
                return setError('Choose a JPEG, PNG or WebP image up to 5 MB.');
              setPhoto(file);
            }} />
          <p className={styles.hint}>JPEG, PNG or WebP up to 5 MB. Only you can see this photo.</p>
          {profile.hasAvatar && <button type="button" className={styles.remove} disabled={busy}
            onClick={() => { setError(''); setRemoving(true); }}>Remove photo</button>}
        </>}
      </> : password ? <>
        <input type="hidden" name="username" autoComplete="username" value={profile.email} />
        <RequiredInput {...required('currentPassword')} label="Current password" type="password"
          autoComplete="current-password" maxLength={FIELD_LIMITS.login.password} />
        <RequiredInput {...required('newPassword')} label="New password, 8 characters or more" type="password"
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
        <button type="submit" className="btn" disabled={!ready || busy || (kind === 'photo' && !removing && !preview)}>
          {busy ? 'Saving…' : password ? 'Save password' : removing ? 'Confirm removal' : kind === 'photo' ? 'Save photo' : 'Save changes'}
        </button>
        <button type="button" className="btn btn-ghost" disabled={busy} onClick={() => close()}>Cancel</button>
      </div>
    </form>
  );
}
