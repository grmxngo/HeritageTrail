'use client';

// The message form of the Contact Us page. Client component: it holds the status and sends the message.
import styles from './ContactForm.module.css';

import { useState } from 'react';
import { sendContactMessage } from '@/lib/api';
import {
  firstErrorKey,
  validateEmail,
  validateFields,
  validateRequired,
  type FieldErrors,
} from '@/lib/validation';
import { FIELD_LIMITS } from '@/lib/field-limits';

type ContactField = 'name' | 'email' | 'message';

export default function ContactForm() {
  // 'sending' disables the button; 'sent' shows the confirmation line.
  const [status, setStatus] = useState<'idle' | 'sending' | 'sent'>('idle');
  const [error, setError] = useState('');
  const [fieldErrors, setFieldErrors] = useState<FieldErrors<ContactField>>({});

  function clearField(field: ContactField) {
    if (fieldErrors[field]) setFieldErrors((prev) => ({ ...prev, [field]: undefined }));
  }

  async function onSubmit(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = e.currentTarget;
    const data = new FormData(form);
    const name = String(data.get('name') || '');
    const email = String(data.get('email') || '');
    const message = String(data.get('message') || '');

    const nextErrors = validateFields<ContactField>({
      name: () => validateRequired(name, 'Name'),
      email: () => validateEmail(email),
      message: () => validateRequired(message, 'Message'),
    });
    const first = firstErrorKey(nextErrors);
    if (first) {
      setFieldErrors(nextErrors);
      setError('Please check the highlighted fields below.');
      form.querySelector<HTMLElement>(`[name="${first}"]`)?.focus();
      return;
    }

    setFieldErrors({});
    setStatus('sending');
    setError('');
    try {
      await sendContactMessage(name.trim(), email.trim(), message.trim());
      form.reset();
      setStatus('sent');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not send the message.');
      setStatus('idle');
    }
  }

  return (
    <form onSubmit={onSubmit} noValidate className={styles.form}>
      {error ? <p className="form-error" role="alert">{error}</p> : null}
      {status === 'sent' ? <p className="form-notice" role="status">Message sent. We reply within two working days.</p> : null}
      <div>
        <label htmlFor="name" className="field-label">Name</label>
        <input
          id="name"
          name="name"
          required
          maxLength={FIELD_LIMITS.contact.name}
          autoComplete="name"
          aria-invalid={fieldErrors.name ? 'true' : undefined}
          aria-describedby={fieldErrors.name ? 'contact-name-error' : undefined}
          onChange={() => clearField('name')}
          className="field-control"
        />
        {fieldErrors.name ? <p id="contact-name-error" className="field-error">{fieldErrors.name}</p> : null}
      </div>
      <div>
        <label htmlFor="email" className="field-label">Email</label>
        <input
          id="email"
          name="email"
          type="email"
          required
          maxLength={FIELD_LIMITS.contact.email}
          autoComplete="email"
          aria-invalid={fieldErrors.email ? 'true' : undefined}
          aria-describedby={fieldErrors.email ? 'contact-email-error' : undefined}
          onChange={() => clearField('email')}
          className="field-control"
        />
        {fieldErrors.email ? <p id="contact-email-error" className="field-error">{fieldErrors.email}</p> : null}
      </div>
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
          className={styles.message}
        ></textarea>
        {fieldErrors.message ? <p id="contact-message-error" className="field-error">{fieldErrors.message}</p> : null}
      </div>
      <button type="submit" className={`btn ${styles.submit}`} disabled={status === 'sending'}>
        {status === 'sending' ? 'Sending…' : 'Send'}
      </button>
    </form>
  );
}
