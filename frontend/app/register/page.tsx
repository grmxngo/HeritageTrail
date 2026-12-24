import { redirect } from 'next/navigation';
import { currentUser } from '@/lib/api/session';
import AuthFrame from '@/features/auth/components/AuthFrame';
import RegistrationPanel from '@/features/auth/components/RegistrationPanel';
import { isConsole, safeReturnPath, type AuthPageProps } from '@/features/auth/lib/auth-return';

export const metadata = {
  title: 'Register',
  robots: { index: false, follow: false },
};

// Registration page. The new member returns to the page they came from, if it is on this site.
export default async function Page({ searchParams }: AuthPageProps) {
  const next = safeReturnPath((await searchParams).next);
  const destination = isConsole(next) ? '/account' : next; // a new member has no console
  // A member who is already logged in has nothing to do here.
  if (await currentUser()) redirect(destination);
  return <AuthFrame><RegistrationPanel destination={destination} /></AuthFrame>;
}
