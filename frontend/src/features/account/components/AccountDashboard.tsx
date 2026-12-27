'use client';
// Member Account page (/account): who is logged in, their programmes, queries with replies, and sent invitations.
import styles from './AccountDashboard.module.css';

import { useCallback, useEffect, useRef, useState } from 'react';
import MotionMark from '@/components/brand/MotionMark';
import { useRouter } from 'next/navigation';
import { fetchAccount } from '@/lib/api';
import { isUnauthorized } from '@/lib/api/http';
import { eventDate, eventClock } from '@/features/events/lib/event-time';
import { MAIL_DELIVERY } from '@/lib/domain-contracts';
import type { AccountData, EventItem } from '@/lib/api';
import { groupEvents } from '@/features/events/lib/event-status';
import PublicationImage from '@/components/ui/PublicationImage';
import { imageProps } from '@/lib/media';
import QueryForm from './QueryForm';
import AccountSettings from './AccountSettings';

// Reads "12 Nov 2026" from an ISO date.
const formatDate = (iso: string) =>
  new Date(iso).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' });

export default function AccountDashboard() {
  const router = useRouter();
  const [data, setData] = useState<AccountData | null>(null);
  const [error, setError] = useState('');
  const read = useRef(0);
  const visit = useRef<string>(undefined);
  const load = useCallback(async () => {
    const request = ++read.current;
    setError('');
    try {
      const account = await fetchAccount(visit.current);
      if (request !== read.current) return;
      if (!account.profile) throw new Error('Could not load your profile.');
      visit.current = account.seenAt;
      setData(account);
    } catch (err) {
      if (request !== read.current) return;
      if (isUnauthorized(err)) {
        setData(null);
        router.replace('/login');
      }
      else setError(err instanceof Error ? err.message : 'Could not load your account.');
    }
  }, [router]);

  useEffect(() => {
    void load();
    function resume() { if (!document.hidden) void load(); }
    document.addEventListener('visibilitychange', resume);
    return () => document.removeEventListener('visibilitychange', resume);
  }, [load]);

  // Refresh an active visit or outstanding reply without touching a question being written.
  useEffect(() => {
    if (!data || error) return;
    const active = data.events.some(event => !event.finished && !event.cancelled && Date.parse(event.endDate) > Date.now());
    if (!active && !data.queries.some(query => !query.reply)) return;
    const timer = setTimeout(() => { if (!document.hidden) void load(); }, 20000);
    return () => clearTimeout(timer);
  }, [data, error, load]);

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

  const { profile, checkedInEventIds, changes, coordinators, fresh, queries, invitations } = data;
  const { upcoming, ongoing, cancelled, past } = groupEvents(data.events);
  // A cancelled programme is news until its day has gone by.
  const missed = (event: EventItem) => Date.parse(event.endDate) <= Date.now();
  const over = [...cancelled.filter(missed), ...past];
  const [next, ...later] = [...ongoing, ...upcoming];
  // What the member can expect of a programme: registered, then checked in at the meeting point, then attended.
  const standing = (event: EventItem) => event.cancelled ? 'Cancelled. ' + event.cancelReason : !checkedInEventIds.includes(event.id) ? past.includes(event) ? event.finished ? 'Not marked present' : 'Awaiting confirmation' : 'Place reserved'
    : event.finished ? 'Attended' : 'Checked in';

  return (
    <div className={styles.account}>
      <AccountSettings key={profile.email} profile={profile} onSaved={load} />
      <div>
        {data.coordinatorEnded && <p role="status">You are no longer a coordinator. Programmes that were still to come go to somebody else.</p>}
        {error && <p className="form-error" role="alert">{error} <button type="button" className="text-link" onClick={load}>Retry</button></p>}
        <section>
          <div className="section-head"><h2>Programmes</h2><a className="text-link" href="/events">Browse programmes</a></div>
          {next ? <NextProgramme event={next} standing={standing(next)} change={changes[next.id]}
            coordinator={coordinators[next.id]} fresh={fresh.includes(next.id)} /> : <p>You have no programme coming up.</p>}
          {cancelled.length + later.length + past.length > 0 && <div className="programme-list">
            {cancelled.filter(event => !missed(event)).map(event => <Row key={event.id} event={event} standing={standing(event)} past fresh={fresh.includes(event.id)} />)}
            {later.map(event => <Row key={event.id} event={event} standing={[standing(event), changes[event.id]].filter(Boolean).join('. ')} fresh={fresh.includes(event.id)} />)}
            {over.map(event => <Row key={event.id} event={event} standing={standing(event)} past />)}
          </div>}
        </section>
        <section>
          <QueryForm key={profile.email} memberId={profile.id} onSent={load} />
          {queries.length === 0 && <p>You have not asked us anything yet.</p>}
          {queries.map(query => (
            <article key={query.id} className={styles.query}>
              <h3>{query.subject}{fresh.includes(query.id) && <> <span className="new-mark">New</span></>}</h3>
              <p className={styles.words}>{query.message}</p>
              {query.reply ? <p className={styles.reply}><strong>Our reply{query.repliedAt && ', ' + formatDate(query.repliedAt)}</strong><br />{query.reply}</p>
                : <small>Sent {formatDate(query.createdAt)}, waiting for a reply</small>}
            </article>
          ))}
        </section>
        <section>
          <div className="section-head"><h2>Invitations</h2><a className="text-link" href="/sites">Choose a site to share</a></div>
          {invitations.length === 0 ? <p>You have not invited anyone yet.</p> : (
            <ul className="invitation-list">
              {invitations.map(invite => (
                <li key={invite.id}>
                  <span>{invite.siteSlug ? <a href={'/sites/' + invite.siteSlug}>{invite.siteName}</a> : invite.siteName} to {invite.toEmail}</span>
                  <span>{deliveries[invite.status] ?? 'Not sent'}, {formatDate(invite.sentAt)}
                    {invite.status !== MAIL_DELIVERY.accepted && invite.siteSlug && <> · <a href={'/sites/' + invite.siteSlug + '#share'}>Send again</a></>}</span>
                </li>
              ))}
            </ul>
          )}
        </section>
      </div>
    </div>
  );
}

const deliveries: Record<string, string> = {
  [MAIL_DELIVERY.accepted]: 'Sent',
  [MAIL_DELIVERY.failed]: 'Could not be sent',
  [MAIL_DELIVERY.unconfirmed]: 'We could not confirm it was sent',
};

// The programme that comes first shows what is needed to get there.
function NextProgramme({ event, standing, change, coordinator, fresh }:
  { event: EventItem; standing: string; change?: string; coordinator?: string; fresh: boolean }) {
  const arrival = event.meetingDate ?? event.startDate;
  const clock = eventClock(arrival, event.timeZone);
  return (
    <a className={`zoom-link ${styles.next}`} href={'/events/' + event.slug}>
      {event.posterUrl && <span className="zoom"><PublicationImage {...imageProps(event.posterUrl)} alt="" width={960} height={640}
        priority sizes="(max-width: 800px) 100vw, 40vw" /></span>}
      <span>
        <strong className={styles.standing} key={standing}>{standing}{fresh && <> <span className="new-mark">New</span></>}</strong>
        <span className={`zoom-title ${styles.name}`}>{event.title}</span>
        <span>Meet on {eventDate(arrival, event.timeZone)} at {clock.time} ({clock.offset})</span>
        <span>{event.venue}</span>
        {coordinator && <span>{coordinator} will meet you there</span>}
        {change && <strong>{change}</strong>}
      </span>
    </a>
  );
}

function Row({ event, standing, past, fresh }: { event: EventItem; standing: string; past?: boolean; fresh?: boolean }) {
  return (
    <a href={'/events/' + event.slug} className={past ? 'past' : undefined}>
      <span><time dateTime={event.startDate}>{eventDate(event.startDate, event.timeZone)}</time></span>
      <span className="name">{event.title}{fresh && <> <span className="new-mark">New</span></>}</span>
      <small>{standing}</small>
    </a>
  );
}
