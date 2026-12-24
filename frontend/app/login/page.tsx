import { redirect } from 'next/navigation';
import { currentUser } from '@/lib/api/session';
import AuthFrame from '@/features/auth/components/AuthFrame';
import LoginPanel from '@/features/auth/components/LoginPanel';
import { safeReturnPath, type AuthPageProps } from '@/features/auth/lib/auth-return';

export const metadata = {
  title: 'Log in',
  robots: { index: false, follow: false },
};

// Login page. After login the member returns to the page they came from, if it is on this site.
export default async function Page({ searchParams }: AuthPageProps) {
  const destination = safeReturnPath((await searchParams).next);
  // A member who is already logged in has nothing to do here.
  if (await currentUser()) redirect(destination);
  return <AuthFrame><LoginPanel destination={destination} /></AuthFrame>;
}
