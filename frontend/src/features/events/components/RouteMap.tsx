import styles from './RouteMap.module.css';

// This drawing only describes the west causeway walk at Angkor Wat. Other programmes have no map.
const landmarks = [/west causeway/i, /outer gallery/i, /second gallery/i, /causeway/i];
const legs = [
  'M36 151H112Q136 151 146 176Q180 261 277 261H498Q567 261 567 210V145',
  'M567 145Q570 110 518 110H406Q355 110 348 152',
  'M348 152C325 173 240 151 166 151',
];

/** Whether the drawing fits these steps. Staff may change them, and then the page shows the list alone. */
export const hasRouteMap = (siteSlug: string | undefined, steps: string[]) =>
  siteSlug === 'angkor-wat' && steps.length === landmarks.length && steps.every((step, at) => landmarks[at].test(step));

/** The walk drawn above its list. Each part of the line fills as the reader passes that stop (see the styles). */
export default function RouteMap() {
  return (
    <div className={styles.map} role="img" aria-label="Drawing of the route through Angkor Wat, not to scale">
      <svg viewBox="0 0 720 310" aria-hidden="true">
        <g fill="none" strokeWidth="4">
          <path d={legs.join(' ')} className={styles.whole} />
          {legs.map(path => <path key={path} d={path} className={styles.leg} pathLength="1" />)}
        </g>
      </svg>
      {landmarks.map((_, at) => <span key={at} aria-hidden="true">{at + 1}</span>)}
    </div>
  );
}
