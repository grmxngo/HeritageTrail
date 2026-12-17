import LoginPanel from '@/features/auth/components/LoginPanel';
import { safeReturnPath } from '@/features/auth/lib/auth-return';

export const metadata = {
  title: 'Log in',
  robots: { index: false, follow: false },
};

export default async function Page({ searchParams }: {
  searchParams: Promise<{ next?: string | string[] }>;
}) {
  const { next } = await searchParams;
  const destination = safeReturnPath(next);
  return <LoginPanel destination={destination} />;
}
