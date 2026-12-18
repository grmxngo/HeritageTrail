import LoginPanel from '@/features/auth/components/LoginPanel';
import { safeReturnPath, type AuthPageProps } from '@/features/auth/lib/auth-return';

export const metadata = {
  title: 'Log in',
  robots: { index: false, follow: false },
};

export default async function Page({ searchParams }: AuthPageProps) {
  return <LoginPanel destination={safeReturnPath((await searchParams).next)} />;
}
