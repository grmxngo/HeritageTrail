'use client';

import { useSubmission } from '@/lib/useSubmission';

import { useRef, useState } from 'react';
import { useRouter } from 'next/navigation';
import { sendMemberQuery } from '@/lib/api';
import { isUnauthorized } from '@/lib/api/http';
import { validateRequired } from '@/lib/validation';
import LoginPanel from '@/features/auth/components/LoginPanel';
import RequiredInput from '@/components/ui/RequiredInput';
import { useFormValidation } from '@/components/ui/useFormValidation';
import { FIELD_LIMITS } from '@/lib/field-limits';
import AccountDialog from './AccountDialog';
import styles from './AccountSettings.module.css';

// Heading of the member's queries with the button that opens the form over the page.
// onSent reloads the account.
export default function QueryForm({ memberId, onSent }: { memberId: string; onSent: () => Promise<void> }) {
  const router = useRouter();
  const submission = useSubmission();
  const [error, setError] = useState('');
  const { ready, fieldErrors, clearField, validate } = useFormValidation<'subject' | 'message'>();
  const [open, setOpen] = useState(false);
  const [notice, setNotice] = useState('');
  const [busy, setBusy] = useState(false);
  // The login ran out while the member was writing. The form stays in the page, hidden, so the text is kept.
  const [expired, setExpired] = useState(false);
  const formRef = useRef<HTMLFormElement>(null);

  // Checks both fields, sends the question, then clears the form.
  async function onQuery(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (busy) return;
    const form = e.currentTarget;
    const fields = new FormData(form);
    const subject = String(fields.get('subject') || '');
    const message = String(fields.get('message') || '');

    if (!validate(form, {
      subject: () => validateRequired(subject, 'Subject'),
      message: () => validateRequired(message, 'Message'),
    })) return;

    setBusy(true);
    setError('');
    setNotice('');
    try {
      // The key stops the same question being saved twice if the member tries again after a lost connection.
      await sendMemberQuery(subject.trim(), message.trim(), submission.key(subject.trim(), message.trim()));
      submission.complete();
      form.reset();
      setOpen(false);
      setNotice('Your question has been sent. The reply will appear here.');
      await onSent();
    } catch (err) {
      if (isUnauthorized(err)) setExpired(true);
      else setError(err instanceof Error ? err.message : 'Could not send your query.');
    } finally {
      setBusy(false);
    }
  }

  // The same member goes on with the draft. A different account must not see it.
  async function onLogin(userId: string) {
    const same = userId === memberId;
    if (!same) { formRef.current?.reset(); submission.complete(); }
    setExpired(false);
    router.refresh();
    if (same) requestAnimationFrame(() => formRef.current?.querySelector('textarea')?.focus());
    else await onSent();
  }

  return (
    <>
      <div className="section-head">
        <h2>Queries</h2>
        <button type="button" className="text-link" aria-haspopup="dialog"
          onClick={() => { setNotice(''); setOpen(true); }}>Raise a query</button>
      </div>
      {notice ? <p className="form-notice" role="status">{notice}</p> : null}
      <AccountDialog title="Raise a query" open={open} onClose={() => setOpen(false)}>
      {error ? <p className="form-error" role="alert">{error}</p> : null}
      {expired && <LoginPanel destination="/account" draft="question"
        resume={user => onLogin(user.id)} cancel={() => window.location.replace('/login')} />}
      <form ref={formRef} hidden={expired} method="post" onSubmit={onQuery} noValidate aria-busy={busy} className={styles.form}>
        <noscript>Enable JavaScript to use this form.</noscript>
        <RequiredInput name="subject" label="Subject"
          readOnly={busy} maxLength={FIELD_LIMITS.account.subject}
          errorId="query-subject-error" error={fieldErrors.subject} onChange={() => clearField('subject')} />
        <div>
          <label htmlFor="message" className="field-label">Message</label>
          <textarea
            id="message"
            name="message"
            rows={5}
            required
            readOnly={busy}
            maxLength={FIELD_LIMITS.account.message}
            aria-invalid={fieldErrors.message ? 'true' : undefined}
            aria-describedby={fieldErrors.message ? 'query-message-error' : undefined}
            onChange={() => clearField('message')}
            className="field-control"
          ></textarea>
          {fieldErrors.message ? <p id="query-message-error" className="field-error">{fieldErrors.message}</p> : null}
        </div>
        <div className={styles.actions}>
          <button type="submit" className="btn" disabled={!ready || busy}>
            {busy ? 'Sending…' : 'Send query'}
          </button>
          <button type="button" className="btn btn-ghost" disabled={busy} onClick={() => setOpen(false)}>Cancel</button>
        </div>
      </form>
      </AccountDialog>
    </>
  );
}
