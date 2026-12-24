import { cache } from 'react';
import { cookies } from 'next/headers';
import type { CurrentUser } from '@/lib/api';
import { API_BASE } from '@/lib/config';
import { AUTH_COOKIE_NAME } from '@/lib/domain-contracts';

// Asks the API who the login cookie belongs to. Any failure counts as logged out.
// The menu and the page share one answer per request.
export const currentUser = cache(async (): Promise<CurrentUser | null> => {
  const ticket = (await cookies()).get(AUTH_COOKIE_NAME)?.value;
  if (!ticket) return null;
  try {
    const response = await fetch(API_BASE + '/api/v1/auth/me', {
      headers: { Cookie: `${AUTH_COOKIE_NAME}=` + encodeURIComponent(ticket) },
      cache: 'no-store',
      redirect: 'error',
      signal: AbortSignal.timeout(2000),
    });
    if (!response.ok) return null;
    const user = await response.json();
    return typeof user?.role === 'string' ? user : null;
  } catch {
    return null;
  }
});
