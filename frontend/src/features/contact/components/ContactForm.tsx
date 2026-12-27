'use client';

import { useSubmission } from '@/lib/useSubmission';

// The message form of the Contact Us page. Client component: it holds the status and sends the message.
import styles from './ContactForm.module.css';

import { useState } from 'react';
import { sendContactMessage } from '@/lib/api';
import { validateEmail, validateRequired } from '@/lib/validation';
import RequiredInput from '@/components/ui/RequiredInput';
import { useFormValidation } from '@/components/ui/useFormValidation';
import { FIELD_LIMITS } from '@/lib/field-limits';

type ContactField = 'name' | 'email' | 'message';

export default function ContactForm({ mailConfigured }: { mailConfigured?: boolean }) {
  // 'sending' disables the button; 'sent' shows the confirmation line.
  const [status, setStatus] = useState<'idle' | 'sending' | 'sent'>('idle');
  const [sentFrom, setSentFrom] = useState('');
  const submission = useSubmission();
  const [error, setError] = useState('');
  const { ready, fieldErrors, clearField, validate } = useFormValidation<ContactField>();

  async function onSubmit(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault();
    // The earlier answer is not about this message.
    setStatus('idle');
    setError('');
    const form = e.currentTarget;
    const data = new FormData(form);
    const name = String(data.get('name') || '');
    const email = String(data.get('email') || '');
    const message = String(data.get('message') || '');

    if (!validate(form, {
      name: () => validateRequired(name, 'Name'),
      email: () => validateEmail(email),
      message: () => validateRequired(message, 'Message'),
    })) return;

    setStatus('sending');
    setError('');
    try {
      await sendContactMessage(name.trim(), email.trim(), message.trim(), submission.key(name.trim(), email.trim(), message.trim()));
      submission.complete();
      form.reset();
      setSentFrom(email.trim());
      setStatus('sent');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not send the message.');
      setStatus('idle');
    }
  }

  return (
    <form method="post" onSubmit={onSubmit} noValidate className={styles.form}>
      {mailConfigured === false && <p>Email replies are off. Staff can read your message here. For a reply, <a className="text-link" href="/account">ask a question in your account</a>. Never send passwords or codes.</p>}
      <noscript>Enable JavaScript to use this form.</noscript>
      {error ? <p className="form-error" role="alert">{error}</p> : null}
      {status === 'sent' ? <p className="form-notice" role="status">Message sent. Our team will review it.{mailConfigured && ` We can reply to ${sentFrom}.`}</p> : null}
      <RequiredInput name="name" label="Name"
        maxLength={FIELD_LIMITS.contact.name} autoComplete="name"
        errorId="contact-name-error" error={fieldErrors.name} onChange={() => clearField('name')} />
      <RequiredInput name="email" label="Email"
        type="email" maxLength={FIELD_LIMITS.contact.email} autoComplete="email"
        errorId="contact-email-error" error={fieldErrors.email} onChange={() => clearField('email')} />
      <div>
        <label htmlFor="message" className="field-label">Message</label>
        <textarea
          id="message"
          name="message"
          rows={5}
          required
          maxLength={FIELD_LIMITS.contact.message}
          aria-invalid={fieldErrors.message ? 'true' : undefined}
          aria-describedby={fieldErrors.message ? 'contact-message-error' : undefined}
          onChange={() => clearField('message')}
          className="field-control"
        ></textarea>
        {fieldErrors.message ? <p id="contact-message-error" className="field-error">{fieldErrors.message}</p> : null}
      </div>
      <button type="submit" className={`btn ${styles.submit}`} disabled={!ready || status === 'sending'}>
        {status === 'sending' ? 'Sending…' : 'Send'}
      </button>
    </form>
  );
}
