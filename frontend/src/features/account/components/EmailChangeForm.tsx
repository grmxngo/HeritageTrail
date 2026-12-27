import { useState } from 'react';
import { changeEmail } from '@/lib/api';
import { isUnauthorized } from '@/lib/api/http';
import styles from './AccountSettings.module.css';

export default function EmailChangeForm({ email, close }: { email: string; close: (notice?: string) => void }) {
  const [codes, setCodes] = useState(false);
  const [sent, setSent] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [done, setDone] = useState(false);

  async function send(action: 'start' | 'confirm' | 'cancel', form: HTMLFormElement) {
    if (busy) return;
    const data = new FormData(form);
    setError('');
    setBusy(true);
    try {
      await changeEmail(action, { expectedEmail: email, ...Object.fromEntries(data) });
      if (action === 'cancel') return close('Email change cancelled. Your address is unchanged.');
      if (action === 'confirm') {
        setDone(true);
        window.location.replace('/account');
        return;
      }
      setSent(true);
      setCodes(true);
    } catch (err) {
      if (isUnauthorized(err)) window.location.replace('/login');
      else setError(err instanceof Error ? err.message : 'Could not confirm the change. Check your account before retrying.');
    } finally { setBusy(false); }
  }

  if (done) return <p role="status">Email changed. Your other sessions have ended.</p>;
  return (
    <form className={styles.form} method="post" aria-busy={busy} onSubmit={e => {
      e.preventDefault();
      void send(codes ? 'confirm' : 'start', e.currentTarget);
    }}>
      <p className={styles.hint}>Your login stays {email} until you verify both addresses. Changing it signs out other devices and cancels password reset links.</p>
      <label className="field-label" htmlFor="new-email">New email</label>
      <input className="field-control" name="newEmail" id="new-email" type="email" autoComplete="email" required readOnly={busy || sent} />
      {codes ? <>
        <p role="status">{sent ? 'Check both inboxes and spam. ' : 'Enter the same new address as before. '}Codes expire after 10 minutes. Five incorrect attempts invalidate them.</p>
        {(['currentCode', 'newCode'] as const).map(key => <div key={key}>
          <label className="field-label" htmlFor={key}>{key === 'currentCode' ? 'Code from current email' : 'Code from new email'}</label>
          <input className="field-control" id={key} name={key} inputMode="numeric" autoComplete="off"
            required pattern="[0-9]{8}" maxLength={8} placeholder="8 digits" readOnly={busy} />
        </div>)}
      </> : <>
        <label className="field-label" htmlFor="verify-password">Current password</label>
        <input className="field-control" name="currentPassword" id="verify-password" type="password" required autoComplete="current-password" readOnly={busy} />
        <p className={styles.hint}>You need access to both inboxes. You can request fresh codes after five minutes.</p>
      </>}
      {error && <p role="alert" className="form-error">{error}</p>}
      <div className={styles.actions}>
        <button type="submit" className="btn" disabled={busy}>{busy ? 'Please wait…' : codes ? 'Confirm change' : 'Send codes'}</button>
        <button type="button" className="btn btn-ghost" disabled={busy} onClick={() => { setError(''); setCodes(!codes); setSent(false); }}>
          {codes ? 'Start again' : 'I have codes'}
        </button>
        {codes && <button type="button" className="btn btn-ghost" disabled={busy}
          onClick={e => void send('cancel', e.currentTarget.form!)}>Cancel change</button>}
      </div>
    </form>
  );
}
