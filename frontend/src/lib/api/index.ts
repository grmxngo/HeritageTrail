import { API_BASE, MEDIA_BASE } from '../config';
import { MEDIA_PREFIXES } from '../domain-contracts';
import { createApiClient } from './http';
import type {
  Site, EventItem, AboutPage, Category, GalleryItem, ContactInfo,
  CurrentUser, AccountData, RegisterBody,
} from './contracts';
export type * from './contracts';

// ---- Media addresses ----------------------------------------------------------------------------------

/**
 * Turns a stored media path ("/images/sites/petra/img0.jpg") into a loadable address. Paths of this site are
 * prefixed with the media base so they go through the same proxy as the API; full web addresses are kept as is.
 */
export const media = (path: string) =>
  /^https?:\/\//i.test(path) ? path : `${MEDIA_BASE}${path.startsWith('/') ? '' : '/'}${path}`;

/**
 * Returns the WebP thumbnail URL for a media-library photograph (/images/thumbs/...),
 * or falls back to the full URL for uploads and external links.
 */
export const mediaThumb = (path: string) => {
  if (!path.startsWith(MEDIA_PREFIXES.images) || path.startsWith(MEDIA_PREFIXES.thumbs)) return media(path);
  return media(MEDIA_PREFIXES.thumbs + path.slice(MEDIA_PREFIXES.images.length).replace(/\.[^.]+$/, '') + '.webp');
};

// ---- The request function -----------------------------------------------------------------------------
const request = createApiClient(API_BASE);
const get = <T>(path: string) => request<T>(path);
const post = <T>(path: string, body: unknown) => request<T>(path, {
  method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
});

// ---- Heritage sites -----------------------------------------------------------------------------------
/** Paged list; `params` is a ready query string such as "category=Temples&q=petra&page=1". */
export const fetchSites = (params?: string) =>
  get<{ total: number; page: number; pageSize: number; items: Site[] }>(`/api/v1/sites${params ? '?' + params : ''}`);

/** Exhausts all site pages so callers needing the full directory never drop records beyond pageSize 50. */
export async function fetchAllSites(filterParams?: string): Promise<{ total: number; items: Site[] }> {
  const base = new URLSearchParams(filterParams ?? '');
  base.set('pageSize', '50');
  base.set('page', '1');
  const first = await fetchSites(base.toString());
  if (first.items.length >= first.total) {
    return { total: first.total, items: first.items };
  }
  const totalPages = Math.ceil(first.total / first.pageSize);
  const pages = await Promise.all(
    Array.from({ length: totalPages - 1 }, (_, i) => {
      const next = new URLSearchParams(base);
      next.set('page', String(i + 2));
      return fetchSites(next.toString());
    }),
  );
  return { total: first.total, items: [first, ...pages].flatMap((p) => p.items) };
}

export const fetchSite = (slug: string) => get<Site>(`/api/v1/sites/${encodeURIComponent(slug)}`);
export const fetchSiteEvents = (slug: string) => get<EventItem[]>(`/api/v1/sites/${encodeURIComponent(slug)}/events`);
/** Sends an invitation mail for one site (members only). */
export const inviteToSite = (slug: string, email: string) =>
  post<{ ok: boolean; delivery: string }>(`/api/v1/sites/${encodeURIComponent(slug)}/invite`, { email });

// ---- Programmes ---------------------------------------------------------------------------------------
/** `all` = every programme (otherwise upcoming only); `type` narrows to one of the four kinds. */
export const fetchEvents = (all = false, type?: string) =>
  get<{ count: number; items: EventItem[] }>(
    `/api/v1/events?${new URLSearchParams({ ...(all ? { all: 'true' } : {}), ...(type ? { type } : {}) })}`);
export const fetchEvent = (slug: string) => get<EventItem>(`/api/v1/events/${encodeURIComponent(slug)}`);
export const fetchInterest = (slug: string) =>
  get<{ interested: boolean }>(`/api/v1/events/${encodeURIComponent(slug)}/interest`);
/** Registers (first call) or withdraws (second call) the member's interest. */
export const toggleInterest = (slug: string) =>
  post<{ interested: boolean }>(`/api/v1/events/${encodeURIComponent(slug)}/interest`, {});

// ---- Organisation content -----------------------------------------------------------------------------
export const fetchAboutPages = () => get<AboutPage[]>('/api/v1/about');
export const fetchCategories = () => get<Category[]>('/api/v1/categories');
export const fetchGallery = () => get<GalleryItem[]>('/api/v1/gallery');
export const fetchContactInfo = () => get<ContactInfo>('/api/v1/contact');
export const sendContactMessage = (name: string, email: string, message: string) =>
  post<{ ok: boolean }>('/api/v1/contact', { name, email, message });

// ---- Accounts -----------------------------------------------------------------------------------------
export const registerUser = (body: RegisterBody) => post<CurrentUser>('/api/v1/auth/register', body);
export const loginUser = (email: string, password: string) =>
  post<CurrentUser>('/api/v1/auth/login', { email, password });
export const logoutUser = () => post<{ ok: boolean }>('/api/v1/auth/logout', {});
export const fetchMe = () => get<CurrentUser>('/api/v1/auth/me');

// ---- The member's account page ------------------------------------------------------------------------
export const fetchAccount = () => get<AccountData>('/api/v1/account');
export const sendAccountQuery = (subject: string, message: string) =>
  post<{ ok: boolean }>('/api/v1/account/queries', { subject, message });
