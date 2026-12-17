import RegistrationPanel from '@/features/auth/components/RegistrationPanel';
import { safeReturnPath } from '@/features/auth/lib/auth-return';

export const metadata = {
  title: 'Register',
  robots: { index: false, follow: false },
};

export default async function Page({ searchParams }: {
  searchParams: Promise<{ next?: string | string[] }>;
}) {
  const { next } = await searchParams;
  const destination = safeReturnPath(next);
  return <RegistrationPanel destination={destination} />;
}
