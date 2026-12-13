// Per-request React cache wrappers so generateMetadata, layouts, and pages share one API fetch per render.
import { cache } from 'react';
import {
  fetchAboutPages,
  fetchCategories,
  fetchContactInfo,
  fetchEvent,
  fetchSite,
} from './index';

export const getCachedSite = cache((slug: string) => fetchSite(slug));
export const getCachedEvent = cache((slug: string) => fetchEvent(slug));
export const getCachedAboutPages = cache(() => fetchAboutPages());
export const getCachedCategories = cache(() => fetchCategories());
export const getCachedContactInfo = cache(() => fetchContactInfo());
