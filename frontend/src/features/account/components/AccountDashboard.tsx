'use client';
// Member Account page (/account): registered programme interests, queries with replies, and sent invitations.
import styles from './AccountDashboard.module.css';

import { useCallback, useEffect, useRef, useState } from 'react';
import Link from 'next/link';
import MotionMark from '@/components/brand/MotionMark';
import { useRouter } from 'next/navigation';
import { fetchEvents, fetchAccount, logoutUser } from '@/lib/api';
import { isUnauthorized } from '@/lib/api/http';
import { eventDate, eventClock } from '@/features/events/lib/event-time';
import { MAIL_DELIVERY } from '@/lib/domain-contracts';
import type { AccountData, EventItem } from '@/lib/api';
import { groupEvents } from '@/features/events/lib/event-status';
import { eventTypeLabel } from '@/features/events/lib/event-types';
import PublicationImage from '@/components/ui/PublicationImage';
import { imageProps } from '@/lib/media';
import QueryForm from './QueryForm';
import AccountSettings from './AccountSettings';
import { AccountIcon, sections } from './Avatar';

// Reads "12 Nov 2026" from an ISO date.
const formatDate = (iso: string) =>
  new Date(iso).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' });

export default function AccountDashboard() {
  const router = useRouter();
  const [data, setData] = useState<AccountData | null>(null);
  const [section, setSection] = useState('profile');
  useEffect(() => {
    function select() {
      const hash = location.hash.slice(1);
      setSection(sections.find(([id]) => id === hash)?.[0] ?? 'profile');
      if (hash) document.getElementById(hash)?.scrollIntoView({ block: 'start' });
    }
    if (!data?.profile.email) return;
    select();
    window.addEventListener('hashchange', select);
    return () => window.removeEventListener('hashchange', select);
  }, [data?.profile.email]);
  const [suggestion, setSuggestion] = useState<EventItem>();
  const [error, setError] = useState('');
  const read = useRef(0);
  const load = useCallback(async () => {
    const request = ++read.current;
    setError('');
    try {
      const account = await fetchAccount();
      if (request !== read.current) return;
      if (!account.profile) throw new Error('Could not load your profile.');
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

  // Refresh an active visit or outstanding reply without replacing the query form.
  useEffect(() => {
    if (!data || error) return;
    const active = data.events.some(event => !event.progress?.finished && Date.parse(event.endDate) > Date.now());
    if (!active && !data.queries.some(query => !query.reply)) return;
    const timer = setTimeout(() => { if (!document.hidden) void load(); }, 20000);
    return () => clearTimeout(timer);
  }, [data, error, load]);

  // Keep a failed public schedule request independent of the private account.
  useEffect(() => {
    if (!data) return;
    const { upcoming, ongoing } = groupEvents(data.events);
    if (upcoming.length || ongoing.length) return;
    let active = true;
    fetchEvents().then(({ items }) => {
      if (active) setSuggestion(items.find(item =>
        Date.parse(item.registrationClosesAt ?? item.startDate) > Date.now() &&
        !item.progress?.finished && !item.progress?.currentStep &&
        (item.progress?.capacity == null || item.progress.registered < item.progress.capacity)));
    }).catch(() => { if (active) setSuggestion(undefined); });
    return () => { active = false; };
  }, [data]);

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

  const { profile, checkedInEventIds, queries, invitations } = data;
  const { upcoming, ongoing, past } = groupEvents(data.events);
  const [next, ...later] = [...ongoing, ...upcoming];
  const featured = next ?? suggestion;

  const replies = queries.filter(query => query.reply).length;
  const failed = invitations.filter(invite => invite.status === MAIL_DELIVERY.failed).length;
  const counts = { profile: null, visits: upcoming.length + ongoing.length, queries: queries.length, invitations: invitations.length };
  return (
    <div className={styles.account}>
      <aside id="profile" className={styles.side} key={profile.email}>
        <AccountSettings profile={profile} onSaved={load} />
        <h2>Account details</h2>
        <dl>
          <dt>Member since</dt><dd>{formatDate(profile.createdAt)}</dd>
          {profile.occupation && <><dt>Occupation</dt><dd>{profile.occupation}</dd></>}
          {profile.organization && <><dt>Organisation</dt><dd>{profile.organization}</dd></>}
        </dl>
        {(profile.phone || profile.address) && <details>
          <summary>Private contact details</summary>
          <dl>
            {profile.phone && <><dt>Phone</dt><dd>{profile.phone}</dd></>}
            {profile.address && <><dt>Address</dt><dd>{profile.address}</dd></>}
          </dl>
        </details>}
        <nav aria-label="Account sections">
          {sections.slice(1).map(([id, label, icon]) => (
            <a href={'#' + id} key={id} aria-current={section === id ? 'location' : undefined}>
              <AccountIcon name={icon} />{label}<span>{counts[id]}</span>
            </a>
          ))}
          <button type="button" onClick={onSignOut}><AccountIcon name="logout" />Log out</button>
        </nav>
      </aside>
      <div className={styles.content}>
        {error && <p className="form-error" role="alert">{error} <button type="button" onClick={load}>Refresh</button></p>}
        <section id="visits" className={styles.visits} aria-label="Programme interests">
          <div className={styles.heading}>
            <h2>My visits</h2>
            <Link href="/events">Browse events →</Link>
          </div>
          <p className={styles.meta}>{counts.visits} scheduled · {checkedInEventIds.length} checked in · {past.length} past</p>
          {featured ? <Visit event={featured} registered={!!next} checkedIn={checkedInEventIds.includes(featured.id)} /> :
            <div className={styles.empty}>
              <p className="eyebrow">Programme interests</p>
              <h2>Plan your next visit</h2>
              <p>Register for a programme to keep its meeting point, itinerary and check-in status here.</p>
            </div>}
          {later.map(event => <VisitRow key={event.id} event={event} checkedIn={checkedInEventIds.includes(event.id)} />)}
          {past.length > 0 && <details className={styles.history}>
            <summary>Past programmes · {past.length}</summary>
            {past.map(event => <VisitRow key={event.id} event={event} checkedIn={checkedInEventIds.includes(event.id)} />)}
          </details>}
        </section>
        <div className={styles.columns} id="queries" data-empty={queries.length === 0}>
          <section>
            <h2>Queries</h2>
            {queries.length > 0 && <p className={styles.meta}>{queries.length - replies} awaiting reply · {replies} answered</p>}
            {queries.length === 0 ? <p>Ask about a meeting point, accessibility or a change to your plans. Replies will appear here.</p> :
              queries.map(query => (
                <article key={query.id} className={styles.query}>
                  <p className={styles.queryStatus}>{formatDate(query.createdAt)} · {query.status}</p>
                  <h3 className={styles.querySubject}>{query.subject}</h3>
                  <p className={styles.queryMessage}>{query.message}</p>
                  {query.reply && <p className={styles.reply}><strong>Staff reply</strong><br />{query.reply}</p>}
                </article>
              ))}
          </section>
          <QueryForm key={profile.email} onSent={load} />
        </div>
        <section className={styles.invitations} id="invitations">
          <div className={styles.heading}>
            <h2>Invitations</h2>
            {invitations.length > 0 && <Link href="/sites">Share a site →</Link>}
          </div>
          {failed > 0 && <p role="status">{failed} failed to send. Check the email address before retrying.</p>}
          {invitations.length === 0 ? (
            <p>No invitations yet. <Link href="/sites">Choose a site to share</Link></p>
          ) : (
            <ul className="invitation-list">
              {invitations.map((invite) => (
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
    </div>
  );
}

function Visit({ event, registered, checkedIn }: { event: EventItem; registered: boolean; checkedIn: boolean }) {
  const arrival = event.meetingDate ?? event.startDate;
  const clock = eventClock(arrival, event.timeZone);
  const step = event.progress?.currentStep;
  const href = '/events/' + event.slug;
  return (
    <article className={styles.visit} data-poster={!!event.posterUrl}>
      {event.posterUrl && <PublicationImage {...imageProps(event.posterUrl)} alt="" width={960} height={400}
        priority sizes="(max-width: 560px) 100vw, 240px" />}
      <div>
        <p className="eyebrow">{registered ? step ? 'On route' : 'Your next visit' : 'Open for registration'} · {eventTypeLabel(event.type)}</p>
        <h3>{event.title}</h3>
        <p><strong>{eventDate(arrival, event.timeZone)} · Meet {clock.time}</strong> ({clock.offset})<br />
          {event.venue}{event.guideName && ' · Guide ' + event.guideName}</p>
        {registered && <p className={styles.checkin}>
          {checkedIn ? 'Checked in' : 'Interest registered'}
          {step ? ' · Stop ' + step + ' of ' + event.itinerary.length :
            event.meetingDate && ' · Starts ' + eventClock(event.startDate, event.timeZone).time}
        </p>}
        {step ? <p>{event.itinerary[step - 1]}</p> : null}
        <div className={styles.actions}>
          <Link className="btn" href={step ? href + '#route' : href}>{step ? 'Follow the group' : registered ? 'Manage visit' : 'View programme'}</Link>
          {registered && <a className="text-link" target="_blank" rel="noopener noreferrer"
            href={'https://www.google.com/maps/dir/?api=1&destination=' + encodeURIComponent(event.venue)}>Directions ↗</a>}
        </div>
      </div>
    </article>
  );
}

function VisitRow({ event, checkedIn }: { event: EventItem; checkedIn: boolean }) {
  const arrival = event.meetingDate ?? event.startDate;
  const clock = eventClock(arrival, event.timeZone);
  return (
    <Link className={styles.row} href={'/events/' + event.slug}>
      <span>{eventDate(arrival, event.timeZone)} · {clock.time} ({clock.offset}) · {checkedIn ? 'Checked in' : 'Interest registered'}</span>
      <strong>{event.title} →</strong>
    </Link>
  );
}
