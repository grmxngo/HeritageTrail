import LoginPanel from '@/features/auth/components/LoginPanel';
import { safeReturnPath, type AuthPageProps } from '@/features/auth/lib/auth-return';

export const metadata = {
  title: 'Log in',
  robots: { index: false, follow: false },
};

// Login page. After login the member returns to the page they came from, if it is on this site.
export default async function Page({ searchParams }: AuthPageProps) {
  return <LoginPanel destination={safeReturnPath((await searchParams).next)} />;
}
