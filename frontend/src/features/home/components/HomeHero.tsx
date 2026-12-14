import Link from 'next/link';
import type { Site, EventItem } from '@/lib/api/contracts';
import { eventClock } from '@/features/events/lib/event-time';
import PlaceStudy from './PlaceStudy';
import art from '../home-art.json';
import styles from './HomeHero.module.css';

export default function HomeHero({ site, programme }: { site?: Site; programme?: EventItem }) {
  const featured = site?.slug === art.siteSlug && art.views.every(view => site.images.includes(view.image));
  const clock = programme && eventClock(programme.startDate, programme.timeZone);
  return (
    <section className={styles.hero} aria-labelledby="home-title">
      <div className={styles.content} data-hero-enter>
        <p className="eyebrow">{featured ? 'Field notes · Granada, Spain' : 'History, architecture & culture'}</p>
        <h1 id="home-title">{featured ? <>Inside the<br /><em>Alhambra.</em></> : <>Places hold<br /><em>our stories.</em></>}</h1>
        <p className={styles.introduction}>{featured
          ? 'Start on the hill above Granada. Then look closer at the carved arches and the shadows they cast across the courtyard.'
          : 'Explore the places, people and traditions that shape our shared heritage.'}</p>
        <div className={styles.actions}>
          <a className="btn" href={site ? '/sites/' + site.slug : '/sites'}>{site ? 'Visit ' + site.name : 'Heritage Sites'} →</a>
          <a className="text-link" href="#discover">Browse all places</a>
        </div>
      </div>
      {site?.images.length ? <PlaceStudy site={site} featured={!!featured} /> : null}
      <Link className={styles.calendar} href={programme ? '/events/' + programme.slug : '/events'}>
        <span className="eyebrow">On the calendar</span>
        {clock && programme && <time dateTime={programme.startDate}>{clock.day} {clock.month} {clock.year} · {clock.time} {clock.offset}</time>}
        <strong>{programme?.title || 'Browse past programmes'} ↗</strong>
      </Link>
    </section>
  );
}
