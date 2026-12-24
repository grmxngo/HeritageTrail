import type { StagePhoto } from '@/components/stage/Stage';
import { stagePhotos } from '@/features/sites/lib/stage-photos';
import type { EventItem, Site } from '@/lib/api/contracts';
import { programmeKey } from '../components/ProgrammeList';
import { eventStatus, isClosed } from './event-status';
import { eventClock } from './event-time';
import { routePhotos } from './route-photos';

/** The photographs of a programme page: its poster on the cover, then one view of the place for each step. */
export function programmeStage(event: EventItem, site?: Site) {
  const held = isClosed(eventStatus(event));
  // The views of the place are daytime photographs, so an evening programme keeps its own.
  const evening = !!event.posterUrl && Number(eventClock(event.startDate, event.timeZone).time.slice(0, 2)) >= 18;
  // The photograph keeps the key it has on the page of its site.
  const places = Object.entries(site ? stagePhotos(site) : {});
  const views = evening ? [] : routePhotos(event).flatMap(view => {
    const known = places.find(([, photo]) => photo.src === view.src);
    return view.src === event.posterUrl || !known ? [] : [known];
  });
  const cover: [string, StagePhoto][] = event.posterUrl
    ? [[programmeKey(event.slug), { src: event.posterUrl, alt: event.title + ', ' + event.venue }]] : [];
  const photos = Object.fromEntries([...cover, ...views].map(([key, photo]): [string, StagePhoto] => [key, { ...photo, held }]));
  const steps = views.length ? views.map(([key]) => key) : Object.keys(photos);
  return { photos, photoOf: (step: number) => steps.length ? steps[step % steps.length] : undefined };
}
