// Per-request React cache wrappers so generateMetadata, layouts, and pages share one API fetch per render.
import { cache } from 'react';
import {
  fetchAboutPages,
  fetchContactInfo,
  fetchEvent,
  fetchGuide,
} from './index';

export const getCachedGuide = cache(fetchGuide);
export const getCachedEvent = cache((slug: string) => fetchEvent(slug));
export const getCachedAboutPages = cache(() => fetchAboutPages());
export const getCachedContactInfo = cache(() => fetchContactInfo());
