'use client';

import { useSubmission } from '@/lib/useSubmission';

import { useState } from 'react';
import { useRouter } from 'next/navigation';
import { sendMemberQuery } from '@/lib/api';
import { isUnauthorized } from '@/lib/api/http';
import { validateRequired } from '@/lib/validation';
import RequiredInput from '@/components/ui/RequiredInput';
import { useFormValidation } from '@/components/ui/useFormValidation';
import { FIELD_LIMITS } from '@/lib/field-limits';
import styles from './AccountDashboard.module.css';

// Form for a member to send a question to the staff. onSent reloads the list of questions.
export default function QueryForm({ onSent }: { onSent: () => Promise<void> }) {
  const router = useRouter();
  const submission = useSubmission();
  const [error, setError] = useState('');
  const { ready, fieldErrors, clearField, validate } = useFormValidation<'subject' | 'message'>();
  const [notice, setNotice] = useState('');
  const [busy, setBusy] = useState(false);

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
    })) {
      setError('Please check the highlighted fields.');
      return;
    }

    setBusy(true);
    setError('');
    setNotice('');
    try {
      // The key stops the same question being saved twice if the member tries again after a lost connection.
      await sendMemberQuery(subject.trim(), message.trim(), submission.key(subject.trim(), message.trim()));
      submission.complete();
      form.reset();
      setNotice('Your query has been sent. Replies will appear here.');
      await onSent();
    } catch (err) {
      // The login has expired.
      if (isUnauthorized(err)) router.replace('/login');
      else setError(err instanceof Error ? err.message : 'Could not send your query.');
    } finally {
      setBusy(false);
    }
  }

  return (
    <section>
      <div className="section-head"><h2>Raise a query</h2></div>
      {error ? <p className="form-error" role="alert">{error}</p> : null}
      {notice ? <p className="form-notice" role="status">{notice}</p> : null}
      <form method="post" onSubmit={onQuery} noValidate className={styles.queryForm}>
        <noscript>Enable JavaScript to use this form.</noscript>
        <RequiredInput name="subject" label="Subject"
          readOnly={busy} maxLength={FIELD_LIMITS.account.subject}
          errorId="query-subject-error" error={fieldErrors.subject} onChange={() => clearField('subject')} />
        <div>
          <label htmlFor="message" className="field-label">Message</label>
          <textarea
            id="message"
            name="message"
            rows={4}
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
        <button type="submit" className={`btn ${styles.submit}`} disabled={!ready || busy}>
          {busy ? 'Sending…' : 'Send query'}
        </button>
      </form>
    </section>
  );
}
