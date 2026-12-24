// Where a visitor goes after signing in. When a member-only action (register interest, invite) stops a visitor,
// the login page is opened with ?next=<that page>. Only addresses that match a known public route are accepted,
// so the parameter can never send anyone to another site.

// Pages of the admin area and of the coordinators. The backend checks the role again on every request.
const CONSOLE = /^\/(?:admin|coordinator)(?:\/[\w/-]*)?(?:\?[\w=&%.+-]*)?$/;
export const isConsole = (path: string) => CONSOLE.test(path);

// Only known routes may receive a post-login redirect.
export function safeReturnPath(value: string | string[] | null | undefined): string {
  if (typeof value === 'string' && isConsole(value)) return value;
  if (typeof value !== 'string' || !/^\/(?:account|sites\/[a-z0-9-]+(?:#share)?|events\/[a-z0-9-]+)$/.test(value)) return '/account';
  return value;
}

// The login address that leads back to the given page.
export function signInUrl(path: string): string {
  return '/login?next=' + encodeURIComponent(safeReturnPath(path));
}

// Only the authenticated role decides which workspace opens. The API authorizes every request.
export function workspace(role: string) {
  if (role === 'admin') return { href: '/admin', label: 'Admin' };
  if (role === 'coordinator') return { href: '/coordinator', label: 'My programmes' };
  return { href: '/account', label: 'Account' };
}

export type AuthPageProps = { searchParams: Promise<{ next?: string | string[] }> };
