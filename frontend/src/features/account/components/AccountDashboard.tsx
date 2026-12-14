'use client';
// Member Account page (/account): registered programme interests, queries with replies, and sent invitations.
import styles from './AccountDashboard.module.css';

import { useCallback, useEffect, useState } from 'react';
import Link from 'next/link';
import { useRouter } from 'next/navigation';
import { fetchMe, fetchAccount, sendAccountQuery, logoutUser } from '@/lib/api';
import { isUnauthorized } from '@/lib/api/http';
import { eventDate } from '@/features/events/lib/event-time';
import { MAIL_DELIVERY } from '@/lib/domain-contracts';
import type { AccountData } from '@/lib/api';
import {
  firstErrorKey,
  validateFields,
  validateRequired,
  type FieldErrors,
} from '@/lib/validation';
import { FIELD_LIMITS } from '@/lib/field-limits';

// Reads "12 Nov 2026" from an ISO date.
const formatDate = (iso: string) =>
  new Date(iso).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' });

type QueryField = 'subject' | 'message';

export default function AccountDashboard() {
  const router = useRouter();
  const [name, setName] = useState('');
  const [data, setData] = useState<AccountData | null>(null);
  const [error, setError] = useState('');
  const [fieldErrors, setFieldErrors] = useState<FieldErrors<QueryField>>({});
  const [notice, setNotice] = useState('');
  const [busy, setBusy] = useState(false);

  function clearField(field: QueryField) {
    if (fieldErrors[field]) setFieldErrors((prev) => ({ ...prev, [field]: undefined }));
  }

  // Loads the member's profile and account data in parallel to avoid a sequential waterfall.
  const load = useCallback(async () => {
    try {
      const [me, account] = await Promise.all([fetchMe(), fetchAccount()]);
      setName(me.name);
      setData(account);
    } catch (err) {
      if (isUnauthorized(err)) router.replace('/login');
      else setError(err instanceof Error ? err.message : 'Could not load your account.');
    }
  }, [router]);

  useEffect(() => { load(); }, [load]);

  async function onSignOut() {
    try {
      await logoutUser();
      router.push('/');
      router.refresh();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not log out. Please retry.');
    }
  }

  // "USER: raise query" — stores the question for the admin.
  async function onQuery(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = e.currentTarget;
    const fields = new FormData(form);
    const subject = String(fields.get('subject') || '');
    const message = String(fields.get('message') || '');

    const nextErrors = validateFields<QueryField>({
      subject: () => validateRequired(subject, 'Subject'),
      message: () => validateRequired(message, 'Message'),
    });
    const first = firstErrorKey(nextErrors);
    if (first) {
      setFieldErrors(nextErrors);
      setError('Please check the highlighted fields.');
      form.querySelector<HTMLElement>(`[name="${first}"]`)?.focus();
      return;
    }

    setFieldErrors({});
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await sendAccountQuery(subject.trim(), message.trim());
      form.reset();
      setNotice('Your query has been sent. Replies will appear here.');
      await load();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not send your query.');
    } finally {
      setBusy(false);
    }
  }

  // While loading, or after a failure that is not "not signed in".
  if (!data && error) {
    return (
      <section className="reading" role="alert">
        <p className="eyebrow">Members</p>
        <h1 className={styles.title}>Account</h1>
        <p>{error}</p>
        <button className="btn" onClick={() => { setError(''); void load(); }}>Retry</button>
      </section>
    );
  }
  if (!data) {
    return (
      <div className="reading">
        <div className={styles.header}>
          <div>
            <p className="eyebrow">Members</p>
            <h1 className={styles.title}>Account</h1>
            <p className={`lede ${styles.intro}`}>Loading your account…</p>
          </div>
        </div>
      </div>
    );
  }

  return (
    <div className="reading">
      <div className={styles.header}>
        <div>
          <p className="eyebrow">Members</p>
          <h1 className={styles.title}>{name}</h1>
          <p className={`lede ${styles.intro}`}>Your programme interest, queries and invitations.</p>
        </div>
        <button type="button" className="btn btn-ghost" onClick={onSignOut}>Log out</button>
      </div>

      {/* Programmes the member registered interest in. */}
      <section>
        <div className="section-head"><h2>Programmes you registered interest in</h2></div>
        {data.events.length === 0 ? (
          <p className={`lede ${styles.emptyEvents}`}>
            You have not registered interest in any programmes yet. <Link href="/events">Browse events</Link> to take part in an upcoming programme.
          </p>
        ) : (
          <div className="cards">
            {data.events.map((event) => (
              <Link key={event.id} href={`/events/${event.slug}`} className="site-card">
                <div className="card-body">
                  <p className="card-kicker">{eventDate(event.startDate, event.timeZone)} · {event.venue}</p>
                  <p className="card-title">{event.title}</p>
                  <p className="card-fact">{event.description}</p>
                </div>
              </Link>
            ))}
          </div>
        )}
      </section>

      {/* Raise a query. */}
      <section>
        <div className="section-head"><h2>Raise a query</h2></div>
        {error ? <p className={styles.error} role="alert">{error}</p> : null}
        {notice ? <p className={styles.notice} role="status">{notice}</p> : null}
        <form onSubmit={onQuery} noValidate className={styles.queryForm}>
          <div>
            <label htmlFor="subject" className="field-label">Subject</label>
            <input
              id="subject"
              name="subject"
              required
              maxLength={FIELD_LIMITS.account.subject}
              aria-invalid={fieldErrors.subject ? 'true' : undefined}
              aria-describedby={fieldErrors.subject ? 'query-subject-error' : undefined}
              onChange={() => clearField('subject')}
              className="field-control"
            />
            {fieldErrors.subject ? <p id="query-subject-error" className="field-error">{fieldErrors.subject}</p> : null}
          </div>
          <div>
            <label htmlFor="message" className="field-label">Message</label>
            <textarea
              id="message"
              name="message"
              rows={4}
              required
              maxLength={FIELD_LIMITS.account.message}
              aria-invalid={fieldErrors.message ? 'true' : undefined}
              aria-describedby={fieldErrors.message ? 'query-message-error' : undefined}
              onChange={() => clearField('message')}
              className={styles.message}
            ></textarea>
            {fieldErrors.message ? <p id="query-message-error" className="field-error">{fieldErrors.message}</p> : null}
          </div>
          <button type="submit" className={`btn ${styles.submit}`} disabled={busy}>
            {busy ? 'Sending…' : 'Send query'}
          </button>
        </form>
      </section>

      {/* Invitations sent, with what happened to each mail. */}
      <section>
        <div className="section-head"><h2>Your invitations</h2></div>
        {data.invitations.length === 0 ? (
          <p>No invitations yet. Open a heritage site and use “Send this place to a friend”.</p>
        ) : (
          <ul className="invitation-list">
            {data.invitations.map((invite) => (
              <li key={invite.id}>
                <span>
                  {invite.toEmail}
                  {invite.siteName ? (
                    <>
                      {' · '}
                      {invite.siteSlug ? <Link href={`/sites/${invite.siteSlug}`}>{invite.siteName}</Link> : invite.siteName}
                    </>
                  ) : null}
                </span>
                <span>
                  {formatDate(invite.sentAt)} · {invite.status === MAIL_DELIVERY.accepted ? 'Sent' : invite.status === MAIL_DELIVERY.failed ? 'Delivery failed' : 'Prepared'}
                </span>
              </li>
            ))}
          </ul>
        )}
      </section>

      {/* Queries with replies. */}
      <section>
        <div className="section-head"><h2>Your queries</h2></div>
        {data.queries.length === 0 ? (
          <p className={`lede ${styles.queryList}`}>You have not raised a query yet.</p>
        ) : (
          <div className={styles.queryList}>
            {data.queries.map((query) => (
              <div key={query.id} className={styles.query}>
                <p className={styles.queryStatus}>{formatDate(query.createdAt)} · {query.status}</p>
                <p className={styles.querySubject}>{query.subject}</p>
                <p className={styles.queryMessage}>{query.message}</p>
                {query.reply ? <p className={styles.reply}>Reply: {query.reply}</p> : null}
              </div>
            ))}
          </div>
        )}
      </section>
    </div>
  );
}
