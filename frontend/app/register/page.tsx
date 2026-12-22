import RegistrationPanel from '@/features/auth/components/RegistrationPanel';
import { safeReturnPath, type AuthPageProps } from '@/features/auth/lib/auth-return';

export const metadata = {
  title: 'Register',
  robots: { index: false, follow: false },
};

// Registration page. The new member returns to the page they came from, if it is on this site.
export default async function Page({ searchParams }: AuthPageProps) {
  return <RegistrationPanel destination={safeReturnPath((await searchParams).next)} />;
}
