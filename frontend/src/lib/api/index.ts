import { API_BASE } from '../config';
import { MAIL_DELIVERY } from '../domain-contracts';
import { ApiError, createApiClient } from './http';
import type {
  Site, SiteSummary, EventItem, AboutPage, Category, GalleryItem, ContactInfo,
  CurrentUser, AccountData, RegisterBody, InterestStatus,
} from './contracts';
export type * from './contracts';

const request = createApiClient(API_BASE);
const get = <T>(path: string) => request<T>(path);
const post = <T>(path: string, body: unknown) => request<T>(path, {
  method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
});

// Heritage sites
/** Paged list; `params` is a ready query string such as "category=Temples&q=petra&page=1". */
const fetchSites = (params?: string, signal?: AbortSignal) =>
  request<{ total: number; page: number; pageSize: number; items: Site[] }>(
    '/api/v1/sites' + (params ? '?' + params : ''), { signal });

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

// These two reads match the directory and guide. Suggestions still request only sites.
export const fetchDirectory = (params: URLSearchParams) =>
  get<{ total: number; pageSize: number; items: Site[]; categories: Category[]; category?: string; suggestions: Pick<Site, 'name' | 'slug'>[]; programmes?: Pick<EventItem, 'title' | 'slug'>[] }>(
    '/api/v1/sites?directory=true&' + params);
export const fetchGuide = (slug: string) =>
  get<{ site: Site; events: EventItem[]; related: SiteSummary[] }>(
    `/api/v1/sites/${encodeURIComponent(slug)}?guide=true`);
/** Sends an invitation mail for one site (members only). */
export async function inviteToSite(slug: string, email: string, expectedMemberId: string, operationId: string) {
  const result = await post<{ ok: boolean; delivery: string }>(`/api/v1/sites/${encodeURIComponent(slug)}/invite`, { email, expectedMemberId, operationId });
  if (result?.ok !== true || result.delivery !== MAIL_DELIVERY.accepted) {
    throw new ApiError(502, 'Could not confirm the invitation. Check your account before trying again.');
  }
  return result;
}

// Programmes
/** `all` = every programme (otherwise upcoming only); `type` narrows to one of the four kinds. */
export const fetchEvents = (all = false, type?: string) =>
  get<{ count: number; items: EventItem[] }>(
    `/api/v1/events?${new URLSearchParams({ ...(all ? { all: 'true' } : {}), ...(type ? { type } : {}) })}`);
export const fetchEvent = (slug: string) => get<EventItem>(`/api/v1/events/${encodeURIComponent(slug)}`);

// A damaged answer must not be shown as "not registered".
function confirmedInterest(result: InterestStatus) {
  if (typeof result?.interested !== 'boolean') throw new ApiError(502, 'Could not confirm your registration.');
  return result;
}

export const fetchInterest = (slug: string) =>
  get<InterestStatus>(`/api/v1/events/${encodeURIComponent(slug)}/interest`).then(confirmedInterest);
/** Send the requested state and the date the visitor saw. */
export const setInterest = (slug: string, interested: boolean, startDate: string, registrationClosesAt: string, attendanceVersion: number) =>
  post<InterestStatus>(`/api/v1/events/${encodeURIComponent(slug)}/interest`, { interested, startDate, registrationClosesAt, attendanceVersion }).then(confirmedInterest);

// A completed request must confirm the write before a form discards its contents.
function confirmedWrite(result: { ok: boolean }) {
  if (result?.ok !== true) throw new ApiError(502, 'The server did not confirm your request.');
  return result;
}

// Organisation content
export const fetchAboutPages = () => get<AboutPage[]>('/api/v1/about');
export const fetchCategories = () => get<Category[]>('/api/v1/categories');
export const fetchGallery = () => get<GalleryItem[]>('/api/v1/gallery');
export const fetchContactInfo = () => get<ContactInfo>('/api/v1/contact');
export const sendContactMessage = (name: string, email: string, message: string, operationId: string) =>
  post<{ ok: boolean }>('/api/v1/contact', { name, email, message, operationId }).then(confirmedWrite);

// Accounts
function signedInUser(user: CurrentUser) {
  if (!user?.id || !user.email) throw new ApiError(502, 'The server did not confirm your session.');
  return user;
}

// Both calls log the member in. The cookie is set by the server.
export const registerUser = (body: RegisterBody) => post<CurrentUser>('/api/v1/auth/register', body).then(signedInUser);
export const loginUser = (email: string, password: string) =>
  post<CurrentUser>('/api/v1/auth/login', { email, password }).then(signedInUser);
/** The answer is the same whether or not the address belongs to a member. */
export const requestPasswordLink = (email: string) =>
  post<{ ok: boolean }>('/api/v1/auth/forgot-password', { email }).then(confirmedWrite);
/** `code` is the part after # in the link from the mail. The member is signed in afterwards. */
export const resetPassword = (code: string, password: string) =>
  post<CurrentUser>('/api/v1/auth/reset-password', { code, password }).then(signedInUser);
export const logoutUser = () => post<{ ok: boolean }>('/api/v1/auth/logout', {}).then(confirmedWrite);
export const fetchMe = () => get<CurrentUser>('/api/v1/auth/me');

// The member's account page
// since: the seenAt of the first answer, so what was new stays marked while the page is open.
export const fetchAccount = (since?: string) =>
  get<AccountData>('/api/v1/account' + (since ? '?since=' + encodeURIComponent(since) : ''));
export const saveAvatar = (profile: AccountData['profile'], photo: File | null) => {
  const body = new FormData();
  body.set('expectedEmail', profile.email);
  body.set('profileVersion', String(profile.profileVersion));
  body.set('actionType', photo ? 'upload' : 'remove');
  if (photo) body.set('photo', photo);
  return request<{ ok: boolean }>('/api/v1/account/avatar', { method: 'POST', body }).then(confirmedWrite);
};
export const updateProfile = (body: {
  expectedEmail: string; profileVersion: number; name: string; occupation: string;
  phone: string; address: string; organization: string;
}) => post<{ ok: boolean }>('/api/v1/account/profile', body).then(confirmedWrite);
export const verifyEmail = (action: 'send' | 'confirm', expectedEmail: string, code?: string) =>
  post<{ ok: boolean }>('/api/v1/account/verification/' + action, { expectedEmail, code }).then(confirmedWrite);

export const changeEmail = (action: 'start' | 'cancel' | 'confirm', body: Record<string, FormDataEntryValue>) =>
  request<{ ok: boolean }>('/api/v1/account/email/' + action, {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
    signal: AbortSignal.timeout(35000),
  }).then(confirmedWrite);

export const changePassword = (body: { expectedEmail: string; currentPassword: string; newPassword: string }) =>
  post<{ ok: boolean }>('/api/v1/account/password', body).then(confirmedWrite);
// The operation id lets the server recognise the same question sent twice.
export const sendMemberQuery = (subject: string, message: string, operationId: string) =>
  post<{ ok: boolean }>('/api/v1/account/queries', { subject, message, operationId }).then(confirmedWrite);

export interface Story {
  id: string;
  author: string;
  title: string;
  intro: string;
  publishedAt: string;
  cover?: string;
  siteSlug?: string;
  siteName?: string;
  eventSlug?: string;
  eventTitle?: string;
}
export const fetchStories = (filter?: { site?: string; event?: string }) => {
  const qs = new URLSearchParams(
    Object.entries(filter ?? {}).filter(([, v]) => !!v) as [string, string][],
  ).toString();
  return get<Story[]>('/api/v1/stories' + (qs ? '?' + qs : ''));
};
export const fetchStory = (id: string) => get<Story & { body: string }>('/api/v1/stories/' + encodeURIComponent(id));
