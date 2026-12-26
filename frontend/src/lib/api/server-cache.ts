// Per-request React cache wrappers so generateMetadata, layouts, and pages share one API fetch per render.
import { cache } from 'react';
import {
  fetchAboutPages,
  fetchContactInfo,
  fetchEvent,
  fetchGuide,
} from './index';
import type { AboutPage } from './contracts';

export const getCachedGuide = cache(fetchGuide);
export const getCachedEvent = cache((slug: string) => fetchEvent(slug));
export const getCachedAboutPages = cache(() => fetchAboutPages());
export const getCachedContactInfo = cache(() => fetchContactInfo());

type Organisation = { email?: string; about: AboutPage[] };
const FRESH_FOR = 60_000;
let kept: { value: Organisation; at: number } | undefined;
let reading: Promise<Organisation> | undefined;

/**
 * The contact email and the About pages for the footer and the names of the team, which stand on many pages.
 * The website keeps them for a minute, or every page view would count three times against the request limit of the API.
 * An edit by staff shows here within that minute, and at once on the About and Contact pages, which read their own.
 * When the API cannot answer, the last answer stays, so these parts never take a page down.
 */
export async function organisation(): Promise<Organisation> {
  if (kept && Date.now() - kept.at < FRESH_FOR) return kept.value;
  // Visitors who arrive together share one reading.
  reading ??= Promise.all([fetchContactInfo(), fetchAboutPages()])
    .then(([contact, about]) => (kept = { value: { email: contact?.email, about }, at: Date.now() }).value)
    .catch(() => kept?.value ?? { about: [] })
    .finally(() => { reading = undefined; });
  return reading;
}
