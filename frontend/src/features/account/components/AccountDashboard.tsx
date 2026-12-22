'use client';
// Member Account page (/account): registered programme interests, queries with replies, and sent invitations.
import styles from './AccountDashboard.module.css';

import { useCallback, useEffect, useState } from 'react';
import Link from 'next/link';
import MotionMark from '@/components/brand/MotionMark';
import { useRouter } from 'next/navigation';
import { fetchMe, fetchAccount, logoutUser } from '@/lib/api';
import { isUnauthorized } from '@/lib/api/http';
import { eventDate, eventClock } from '@/features/events/lib/event-time';
import { MAIL_DELIVERY } from '@/lib/domain-contracts';
import type { AccountData } from '@/lib/api';
import QueryForm from './QueryForm';

// Reads "12 Nov 2026" from an ISO date.
const formatDate = (iso: string) =>
  new Date(iso).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' });

export default function AccountDashboard() {
  const router = useRouter();
  const [name, setName] = useState('');
  const [data, setData] = useState<AccountData | null>(null);
  const [error, setError] = useState('');
  // Loads the member's profile and account data in parallel to avoid a sequential waterfall.
  const load = useCallback(async () => {
    setError('');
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
      window.location.replace('/');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not log out. Please retry.');
    }
  }

  // While loading, or after a failure that is not "not signed in".
  if (!data && error) {
    return (
      <section className="reading" role="alert">
        <h1 className={styles.title}>Account</h1>
        <p>{error}</p>
        <button className="btn" onClick={load}>Retry</button>
      </section>
    );
  }
  if (!data) {
    return (
      <div className="reading">
        <div className={styles.header}>
          <div>
            <h1 className={styles.title}>Account</h1>
            <p className={`lede ${styles.intro}`} role="status">
              <MotionMark variant="loop" className={styles.mark} /> Loading your account…
            </p>
          </div>
        </div>
      </div>
    );
  }

  return (
    <div className="reading">
      <div className={styles.header}>
        <div>
          <h1 className={styles.title}>{name}</h1>
        </div>
        <button type="button" className="btn btn-ghost" onClick={onSignOut}>Log out</button>
      </div>

      {error && <p className="form-error" role="alert">{error}</p>}

      {/* Programmes the member registered interest in. */}
      <section>
        <div className="section-head"><h2>Programme interests</h2></div>
        {data.events.length === 0 ? (
          <p className={`lede ${styles.emptyEvents}`}>
            No saved interests yet. <Link href="/events">Browse events</Link>
          </p>
        ) : (
          <div className="cards">
            {data.events.map((event) => (
              <Link key={event.id} href={`/events/${event.slug}`} className="site-card">
                <div className="card-body">
                  <p className="card-kicker">{eventDate(event.startDate, event.timeZone)} · {event.venue}<br />
                    {event.meetingDate && <>Meet {eventClock(event.meetingDate, event.timeZone).time} · </>}
                    Starts {eventClock(event.startDate, event.timeZone).time} local time</p>
                  <p className="card-title">{event.title}</p>
                </div>
              </Link>
            ))}
          </div>
        )}
      </section>

      <QueryForm onSent={load} />

      {/* Queries with replies. */}
      <section>
        <div className="section-head"><h2>Queries</h2></div>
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

      {/* Invitations sent, with what happened to each mail. */}
      <section>
        <div className="section-head"><h2>Invitations</h2></div>
        {data.invitations.length === 0 ? (
          <p>No invitations yet. <Link href="/sites">Choose a site to share</Link></p>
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
                  {formatDate(invite.sentAt)} · {invite.status === MAIL_DELIVERY.accepted ? 'Accepted for sending' : invite.status === MAIL_DELIVERY.failed ? 'Delivery failed' : invite.status === MAIL_DELIVERY.unconfirmed ? 'Delivery unconfirmed — contact staff before resending' : 'Unsent'}
                </span>
              </li>
            ))}
          </ul>
        )}
      </section>
    </div>
  );
}
