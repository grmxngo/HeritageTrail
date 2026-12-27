import { useState } from 'react';
import { verifyEmail } from '@/lib/api';
import { isUnauthorized } from '@/lib/api/http';
import styles from './AccountSettings.module.css';

export default function VerifyEmailForm({ email, close, onSaved }: {
  email: string; close: (message?: string) => void; onSaved: () => Promise<void>;
}) {
  const [busy, setBusy] = useState(false);
  const [sent, setSent] = useState(false);
  const [error, setError] = useState('');
  const [code, setCode] = useState('');

  async function run(action: 'send' | 'confirm') {
    if (busy) return;
    setBusy(true);
    setError('');
    try {
      await verifyEmail(action, email, action === 'send' ? undefined : code);
      if (action === 'send') {
        setSent(true);
        setCode('');
        document.getElementById('verification-code')?.focus();
      } else {
        await onSaved();
        close('Email verified.');
      }
    } catch (err) {
      if (isUnauthorized(err)) window.location.replace('/login');
      else setError(err instanceof Error ? err.message : 'Could not confirm the request. Try again.');
    } finally { setBusy(false); }
  }

  return (
    <form method="post" className={styles.form} aria-busy={busy} onSubmit={e => { e.preventDefault(); void run('confirm'); }}>
      <p>Confirm that you can receive messages at <strong>{email}</strong>.</p>
      <button type="button" className="btn btn-ghost" onClick={() => void run('send')} disabled={busy}>
        {sent ? 'Send another code' : 'Send verification code'}
      </button>
      {sent && <p role="status">Check your inbox and spam folder. You can request a new code in five minutes.</p>}
      <label htmlFor="verification-code" className="field-label">Verification code</label>
      <input className="field-control" id="verification-code" autoComplete="one-time-code" inputMode="numeric"
        required pattern="[0-9]{8}" placeholder="8 digits" maxLength={8} readOnly={busy}
        value={code} onChange={event => { setCode(event.target.value); setError(''); }} />
      <p className={styles.hint}>The latest code expires in 10 minutes or after five incorrect attempts. You can close this window and return to enter it.</p>
      {error && <p role="alert" className="form-error">{error}</p>}
      <div className={styles.actions}>
        <button className="btn" type="submit" disabled={busy}>{busy ? 'Please wait…' : 'Confirm email'}</button>
        <button className="btn btn-ghost" type="button" disabled={busy} onClick={() => close()}>Close</button>
      </div>
    </form>
  );
}
