'use client';

import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import InterestButton from '@/features/events/components/InterestButton';
import PublicationImage from '@/components/ui/PublicationImage';
import { thumbnailProps } from '@/lib/media';
import type { EventItem, InterestStatus, ProgrammeProgress } from '@/lib/api';
import type { SitePhoto } from '@/features/sites/lib/site-photos';
import styles from './page.module.css';

function announcement(old: InterestStatus, next: InterestStatus) {
  if (next.interested !== old.interested) return next.interested ? 'Interest registered' : 'Interest withdrawn';
  if (!!next.checkedIn !== !!old.checkedIn) return next.checkedIn ? 'Checked in by your coordinator' : 'Check-in reversed';
  if (next.progress?.finished && !old.progress?.finished) return 'Programme finished';
  if (next.progress?.currentStep && next.progress.currentStep !== old.progress?.currentStep)
    return 'The group reached stop ' + next.progress.currentStep;
  if (next.photos?.some(photo => !old.photos?.some(item => item.id === photo.id))) return 'New programme photographs';
  if (next.progress && next.progress.registered !== old.progress?.registered) return next.progress.registered + ' registered';
  if (next.progress?.present != null && next.progress.present !== old.progress?.present) return next.progress.present + ' checked in';
  return '';
}

function GroupSize({ group, closed, ended, status }: {
  group: ProgrammeProgress; closed: boolean; ended: boolean; status?: InterestStatus;
}) {
  const { registered, present, capacity, minimum, currentStep, finished } = group;
  const waiting = !currentStep && !finished && !ended;
  const open = waiting && !closed;
  const available = capacity == null ? null : Math.max(0, capacity - registered);
  const checked = present ?? 0;
  const remaining = registered - checked;
  // The row is a preview. Only the counters describe total capacity.
  const visible = Math.min(12, open ? capacity ?? 12 : registered);
  const mine = status?.interested ? (status.checkedIn ? 0 : Math.min(checked, visible - 1)) : -1;
  return (
    <section className={styles.group} aria-label="Group size">
      <details>
        <summary aria-label="Group size"><span className={styles.groupLabel}>Group size</span><span className={styles.info} aria-hidden="true">i</span></summary>
        {waiting && <small>Minimum {minimum} present to start.</small>}
        {open && capacity == null && <small>There is no fixed group limit.</small>}
        {present != null && <small>
          {checked + ' checked in'}{remaining > 0 && ' · ' + remaining + (waiting ? ' pending' : ' not checked in')}
        </small>}
        {status?.interested && <small>Your figure is underlined.</small>}
      </details>
      <div className={styles.totals}>
        <span><strong>{registered}</strong> registered</span>
        {open ? <span><strong>{available ?? '∞'}</strong> available</span>
          : present != null && <span><strong>{present}</strong> checked in</span>}
      </div>
      {capacity != null && <progress className="sr-only" aria-label="Places taken" value={registered} max={capacity} />}
      {visible > 0 && <div className={styles.people} aria-hidden="true" data-open-ended={open && capacity == null}>
        {Array.from({ length: visible }, (_, i) => {
          const isPresent = i === mine ? status?.checkedIn : i < checked;
          const color = i >= registered ? styles.available : isPresent ? styles.present
            : waiting && present != null ? styles.pending : styles.neutral;
          return <svg key={i} className={color} data-mine={mine === i} viewBox="0 0 12 24" fill="currentColor">
            <circle cx="6" cy="3.5" r="3" />
            <path d="M1 16V10Q1 7.5 4 7.5H8Q11 7.5 11 10V16H9L8.5 23H3.5L3 16Z" />
          </svg>;
        })}
        {registered > visible && <small>+{registered - visible}</small>}
      </div>}
    </section>
  );
}

export default function Programme({ event, facts, children, gallery, deadline, walkDetails, views, initialTime }: {
  event: EventItem; facts: ReactNode; children: ReactNode; gallery: ReactNode; deadline?: ReactNode; walkDetails?: ReactNode;
  views: SitePhoto[];
  initialTime: number;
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
    // A long preview collapses to a single live stop. Keep readers of that route in view.
    if (next.progress?.currentStep && !previous.current?.progress?.currentStep) {
      const route = document.getElementById('route');
      if (route?.classList.contains(styles.story)) {
        const bounds = route.getBoundingClientRect();
        if (bounds.top < 0 && bounds.bottom > innerHeight / 2) route.scrollIntoView({ behavior: 'instant' });
      }
    }
    previous.current = next;
    setStatus(next);
  }, []);
  useEffect(() => {
    if (!notice) return;
    const timer = setTimeout(() => setNotice(''), 4000);
    return () => clearTimeout(timer);
  }, [notice]);

  const walk = event.type === 'walk';
  const group = status?.progress ?? event.progress;
  const now = status ? Date.now() : initialTime;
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
  const tools = (
    <div className={styles.tools}>
      <button type="button" onClick={share}>{walk ? 'Share' : 'Share programme ↗'}</button>
      {!group?.finished && <a href={'https://calendar.google.com/calendar/render?' + calendar}
        target="_blank" rel="noopener noreferrer">Add to Google Calendar ↗</a>}
    </div>
  );
  return (
    <div className={styles.layout}>
      <article className={styles.intro}>
        {children}
        {walk ? <div className={styles.summary}>
          <details>
            <summary>{group?.currentStep || group?.finished || now >= Date.parse(event.endDate) ? 'Walk details' : 'Before you go'}</summary>
            {walkDetails}
            {tools}
          </details>
          {steps.length > 0 && <a href="#route">
            {group?.currentStep && !group.finished ? 'Group at stop ' + group.currentStep :
              steps.length + (steps.length === 1 ? ' stop' : ' stops')} ↓
          </a>}
        </div> : <>
          <h2 className="sr-only">About this programme</h2>
          <p>{event.description}</p>
          {tools}
        </>}
      </article>
      <aside aria-label={walk ? 'Walk registration' : undefined}>
        {facts}
        {group && <GroupSize group={group} status={status} ended={now >= Date.parse(event.endDate)}
          closed={!!status?.registrationClosed || now >= Date.parse(event.registrationClosesAt ?? event.startDate)} />}
        <InterestButton slug={event.slug} startDate={event.startDate} attendanceVersion={event.attendanceVersion}
          closesAt={event.registrationClosesAt ?? event.startDate} onUpdate={update}
          full={group?.capacity != null && group.registered >= group.capacity} deadline={deadline} />
        {!walk && steps.length > 0 && <a className={styles.jump} href="#route">{group?.finished ? 'Finished' : group?.currentStep
          ? 'Group at stop ' + group.currentStep : 'Explore the route'} · {steps.length} stops ↓</a>}
      </aside>
      <div className={styles.route}>
        {/* Start following the group even when the visitor previewed the route before departure. */}
        {steps.length > 0 && <Itinerary key={group?.currentStep ? 'started' : 'preview'} event={event}
          current={group?.currentStep ?? 0} finished={!!group?.finished} views={views} photos={photos} />}
        {!walk && group?.finished && photos?.length === 0 && <p>No programme photos published yet.</p>}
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
const legs = [
  'M103 195Q200 261 277 261H498Q567 261 567 210V145',
  'M567 145Q570 110 518 110H406Q355 110 348 152',
  'M348 152C325 173 240 151 166 151',
];

// Distance to scroll to each stop. Desktop maps the first and last stop to the
// start and end of the sticky panel. On phones the text passes below the panel.
function routePosition(list: HTMLOListElement, panel: HTMLDivElement) {
  const rows = list.getBoundingClientRect();
  const pin = parseFloat(getComputedStyle(panel).top);
  const stacked = list.offsetLeft === panel.offsetLeft;
  if (stacked) {
    const bottom = pin + panel.offsetHeight;
    const line = bottom + (innerHeight - bottom) / 3;
    return (row: Element) => {
      const rect = row.getBoundingClientRect();
      return rect.top + rect.height / 2 - line;
    };
  }
  const first = list.firstElementChild!.getBoundingClientRect();
  const last = list.lastElementChild!.getBoundingClientRect();
  const travel = Math.max(1, rows.height - panel.offsetHeight);
  const span = rows.height - (first.height + last.height) / 2;
  return (row: Element) => {
    const rect = row.getBoundingClientRect();
    const center = rect.top + rect.height / 2;
    return rows.top - pin + (center - rows.top - first.height / 2) / span * travel;
  };
}

// Scrolling is a local preview only. Once staff start the programme the live controls own selection.
function useRoutePreview(enabled: boolean, select: (stop: number) => void) {
  const list = useRef<HTMLOListElement>(null);
  const panel = useRef<HTMLDivElement>(null);
  const [active, setActive] = useState(false);
  useEffect(() => {
    if (!enabled) return;
    const media = matchMedia('(min-height: 640px) and (prefers-reduced-motion: no-preference)');
    const sync = () => setActive(media.matches);
    sync();
    media.addEventListener('change', sync);
    return () => media.removeEventListener('change', sync);
  }, [enabled]);

  const story = enabled && active;
  useEffect(() => {
    if (!story) return;
    const stops = list.current!;
    const visual = panel.current!;
    let frame = 0;
    function read() {
      frame = 0;
      const bounds = stops.getBoundingClientRect();
      if (bounds.top > innerHeight || bounds.bottom < 0) return;
      const distance = routePosition(stops, visual);
      let closest = Infinity;
      let stop = 1;
      for (let i = 0; i < stops.children.length; i++) {
        const gap = Math.abs(distance(stops.children[i]));
        if (gap >= closest) break;
        closest = gap;
        stop = i + 1;
      }
      select(stop);
    }
    function schedule() {
      if (!frame) frame = requestAnimationFrame(read);
    }
    read();
    window.addEventListener('scroll', schedule, { passive: true });
    window.addEventListener('resize', schedule);
    return () => {
      cancelAnimationFrame(frame);
      window.removeEventListener('scroll', schedule);
      window.removeEventListener('resize', schedule);
    };
  }, [story, select]);
  function reveal(stop: number) {
    if (!story || !list.current || !panel.current) return;
    const distance = routePosition(list.current, panel.current);
    window.scrollBy({ top: distance(list.current.children[stop - 1]), behavior: 'instant' });
  }
  return { story, list, panel, reveal };
}

function Itinerary({ event, current, finished, views, photos }: {
  event: EventItem; current: number; finished: boolean; views: SitePhoto[]; photos: InterestStatus['photos'];
}) {
  const steps = event.itinerary;
  const walk = event.type === 'walk';
  const illustrated = walk && event.site?.slug === 'angkor-wat' && steps.length === landmarks.length &&
    steps.every((step, i) => landmarks[i].test(step));
  const [preview, setPreview] = useState<number | null>(null);
  const { story, list: stops, panel, reveal } = useRoutePreview(
    current === 0 && !finished && steps.length >= 3 && views.length > 1, setPreview);
  const selected = preview ?? (current || 1);
  const published = photos?.find(photo => photo.step === selected);
  const view = views.length ? views[(selected - 1) % views.length] : undefined;
  const image = published?.imageUrl ?? view?.src;
  const following = current > 0 && !finished;
  const pick = (stop: number) => {
    setPreview(stop === current ? null : stop);
    reveal(stop);
  };
  const list = <ol ref={stops} className={styles.itinerary}>
    {steps.map((step, i) => <li key={i}>
      <button type="button" aria-current={following && current === i + 1 ? 'step' : undefined}
        aria-pressed={selected === i + 1} onClick={() => pick(i + 1)}>
        <span>{i + 1}</span><span>{step}</span>
      </button>
    </li>)}
  </ol>;
  return (
    <section id="route" aria-label="Itinerary" className={story ? styles.story : undefined}>
      <header>
        <h2>{walk ? 'Route' : 'The itinerary'}</h2>
        {(!walk || finished || (following && preview !== null)) && <span className="eyebrow">
          {finished ? 'Finished' : following ? 'Group at stop ' + current : steps.length === 1 ? '1 stop' : steps.length + ' stops'}
        </span>}
      </header>
      <div className={styles.chapters}>
        <div ref={panel} className={styles.panel}>
          {illustrated && <>
            <div className={styles.map} role="group" aria-label="Angkor Wat schematic route, not to scale">
              <svg viewBox="0 0 720 310" aria-hidden="true">
                <g fill="none" strokeWidth="4">
                  <path d={legs.join(' ')} stroke="var(--accent-alt)" strokeDasharray="8 6" />
                  {legs.map((d, i) => <path key={d} d={d} className={styles.leg} stroke="var(--forest)"
                    pathLength="1" strokeDasharray="1" strokeDashoffset={selected > i + 1 ? 0 : 1} />)}
                </g>
              </svg>
              {steps.map((step, i) => <button key={i} type="button" aria-label={'Map stop ' + (i + 1) + ', ' + step}
                aria-pressed={selected === i + 1} onClick={() => pick(i + 1)}>{i + 1}</button>)}
            </div>
          </>}
          <div className={styles.stop}>
            {image && <figure className={styles.scene}>
              <PublicationImage key={image} {...thumbnailProps(image)} width={480} height={320}
                alt={published?.caption ?? view?.alt ?? event.site?.name ?? ''}
                style={{ objectPosition: published ? undefined : view?.focus }}
                sizes={story ? '(max-width: 740px) 100vw, 560px' : '(max-width: 640px) 100vw, 320px'} />
              {(published || !walk) && <figcaption>{published ? 'From this stop' : event.site?.name}</figcaption>}
            </figure>}
            <div className={styles.focus}>
              {steps.length > 1 && <div>
                <button type="button" aria-label="Previous stop" disabled={selected === 1} onClick={() => pick(selected - 1)}>←</button>
                <span>{following ? preview === null ? 'Current stop' : 'Preview' : 'Stop'} {selected} / {steps.length}</span>
                <button type="button" aria-label="Next stop" disabled={selected === steps.length} onClick={() => pick(selected + 1)}>→</button>
              </div>}
              {!story && <p aria-live="polite"><span key={selected}>{steps[selected - 1]}</span></p>}
              {following && preview !== null && <button type="button" onClick={() => setPreview(null)}>Follow the group</button>}
            </div>
          </div>
        </div>
        {steps.length > 1 && (walk && !story ? <details>
          <summary>Full itinerary</summary>
          {list}
        </details> : list)}
      </div>
    </section>
  );
}
