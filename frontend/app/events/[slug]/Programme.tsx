'use client';

import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import InterestButton from '@/features/events/components/InterestButton';
import PublicationImage from '@/components/ui/PublicationImage';
import { thumbnailProps } from '@/lib/media';
import type { EventItem, InterestStatus } from '@/lib/api';
import styles from './page.module.css';

function announcement(old: InterestStatus, next: InterestStatus) {
  if (next.interested !== old.interested) return next.interested ? 'Interest registered' : 'Interest withdrawn';
  if (!!next.checkedIn !== !!old.checkedIn) return next.checkedIn ? 'Checked in by your coordinator' : 'Check-in reversed';
  if (next.progress?.finished && !old.progress?.finished) return 'Programme finished';
  if (next.progress?.currentStep && next.progress.currentStep !== old.progress?.currentStep)
    return 'The group reached stop ' + next.progress.currentStep;
  if (next.photos?.some(photo => !old.photos?.some(item => item.id === photo.id))) return 'New programme photographs';
  if (next.progress && next.progress.registered !== old.progress?.registered) return next.progress.registered + ' registered';
  return '';
}

export default function Programme({ event, facts, children, gallery }: {
  event: EventItem; facts: ReactNode; children: ReactNode; gallery: ReactNode;
}) {
  const previous = useRef<InterestStatus | null>(null);
  const [status, setStatus] = useState<InterestStatus>();
  const [notice, setNotice] = useState('');
  const update = useCallback((result: InterestStatus) => {
    // A write confirms the new count. Only the status read includes photographs.
    const next = { ...previous.current, ...result };
    if (previous.current) {
      const message = announcement(previous.current, next);
      if (message) setNotice(message);
    }
    previous.current = next;
    setStatus(next);
  }, []);
  useEffect(() => {
    if (!notice) return;
    const timer = setTimeout(() => setNotice(''), 4000);
    return () => clearTimeout(timer);
  }, [notice]);

  const group = status?.progress ?? event.progress;
  const photos = status?.photos;
  const steps = event.itinerary;
  const calendarTime = (instant: string) => new Date(instant).toISOString().replace(/[-:]/g, '').slice(0, 15) + 'Z';
  const calendar = new URLSearchParams({
    action: 'TEMPLATE', text: event.title, location: [event.venue, event.site?.location].filter(Boolean).join(', '),
    dates: calendarTime(event.meetingDate ?? event.startDate) + '/' + calendarTime(event.endDate),
  });
  async function share() {
    try {
      const url = location.origin + location.pathname;
      if (navigator.share) await navigator.share({ title: event.title, url });
      else {
        await navigator.clipboard.writeText(url);
        setNotice('Programme link copied');
      }
    } catch (error) {
      if (!(error instanceof Error && error.name === 'AbortError')) setNotice('Copy the programme link from the address bar.');
    }
  }
  return (
    <div className={styles.layout}>
      <article className={styles.intro}>
        {children}
        <div className={styles.tools}>
          <button type="button" onClick={share}>Share programme ↗</button>
          {!group?.finished && <a href={'https://calendar.google.com/calendar/render?' + calendar}
            target="_blank" rel="noopener noreferrer">Add to Google Calendar ↗</a>}
        </div>
      </article>
      <aside>
        {facts}
        {group && <section className={styles.group} aria-label="Group size">
          <div>
            <strong>{group.registered}</strong> registered
            {group.capacity != null && <span> / {group.capacity} places</span>}
          </div>
          {group.capacity != null && <progress aria-label="Places taken" value={group.registered} max={group.capacity} />}
          <small>Minimum {group.minimum} present to start{!group.currentStep && !status?.registrationClosed && (group.capacity == null
            ? ' · No limit set' : ' · ' + Math.max(0, group.capacity - group.registered) + ' places left')}</small>
        </section>}
        <InterestButton slug={event.slug} startDate={event.startDate} attendanceVersion={event.attendanceVersion}
          closesAt={event.registrationClosesAt ?? event.startDate} onUpdate={update}
          full={group?.capacity != null && group.registered >= group.capacity} />
        {steps.length > 0 && <a className={styles.jump} href="#route">{group?.finished ? 'Finished' : group?.currentStep
          ? 'Group at stop ' + group.currentStep : 'Explore the route'} · {steps.length} stops ↓</a>}
      </aside>
      <div className={styles.route} id="route">
        {/* Start following the group even when the visitor previewed the route before departure. */}
        {steps.length > 0 && <Itinerary key={group?.currentStep ? 'started' : 'preview'} event={event}
          current={group?.currentStep ?? 0} finished={!!group?.finished} />}
        {group?.finished && photos?.length === 0 && <p>No programme photos published yet.</p>}
        {photos === undefined ? gallery : photos.length > 0 && <section aria-label="Related photographs">
          <h2>From the programme</h2>
          <div className={styles.photos}>
            {photos.map(photo => <a key={photo.id} href={'/gallery?kind=event&photo=' + encodeURIComponent(photo.id)}>
              <PublicationImage {...thumbnailProps(photo.imageUrl)} width={320} height={200} sizes="240px" alt="" />
              {photo.caption}
            </a>)}
          </div>
        </section>}
      </div>
      <div role="status" className={styles.toast}>{notice}</div>
    </div>
  );
}

// This drawing only describes the west causeway walk. Other programmes use their own ordered stops.
const landmarks = [/west causeway/i, /outer gallery/i, /second gallery/i, /causeway/i];
function Itinerary({ event, current, finished }: { event: EventItem; current: number; finished: boolean }) {
  const steps = event.itinerary;
  const illustrated = event.site?.slug === 'angkor-wat' && steps.length === landmarks.length &&
    steps.every((step, i) => landmarks[i].test(step));
  const [preview, setPreview] = useState<number | null>(null);
  const selected = preview ?? (current || 1);
  const following = current > 0 && !finished;
  const pick = (stop: number) => setPreview(stop === current ? null : stop);
  return (
    <section aria-label="Itinerary">
      <header>
        <h2>The itinerary</h2>
        <span className="eyebrow">{finished ? 'Finished' : following ? 'Group at stop ' + current : steps.length + ' stops'}</span>
      </header>
      {illustrated && <>
        <div className={styles.map}>
          <svg viewBox="0 0 720 310" aria-hidden="true">
            <path d="M103 195Q200 261 277 261H498 Q567 261 567 210V145Q570 110 518 110H406Q355 110 348 152C325 173 240 151 166 151"
              fill="none" stroke="var(--accent-alt)" strokeWidth="4" strokeDasharray="8 6" />
          </svg>
          {steps.map((step, i) => <button key={i} type="button" aria-label={'Map stop ' + (i + 1) + ', ' + step}
            aria-pressed={selected === i + 1} onClick={() => pick(i + 1)}>{i + 1}</button>)}
        </div>
        <small>Angkor Wat · Schematic route, not to scale</small>
      </>}
      <div className={styles.focus}>
        <div>
          <button type="button" aria-label="Previous stop" disabled={selected === 1} onClick={() => pick(selected - 1)}>←</button>
          <span>{following && selected === current ? 'Current stop' : 'Stop'} {selected} / {steps.length}</span>
          <button type="button" aria-label="Next stop" disabled={selected === steps.length} onClick={() => pick(selected + 1)}>→</button>
        </div>
        <p aria-live="polite">{steps[selected - 1]}</p>
        {following && preview !== null && <button type="button" onClick={() => setPreview(null)}>Follow the group</button>}
      </div>
      <ol className={styles.itinerary}>
        {steps.map((step, i) => <li key={i}>
          <button type="button" aria-current={following && current === i + 1 ? 'step' : undefined}
            aria-pressed={selected === i + 1} onClick={() => pick(i + 1)}>
            <span>{i + 1}</span><span>{step}</span>
          </button>
        </li>)}
      </ol>
    </section>
  );
}
