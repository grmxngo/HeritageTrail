import RegistrationPanel from '@/features/auth/components/RegistrationPanel';
import { safeReturnPath, type AuthPageProps } from '@/features/auth/lib/auth-return';

export const metadata = {
  title: 'Register',
  robots: { index: false, follow: false },
};

export default async function Page({ searchParams }: AuthPageProps) {
  return <RegistrationPanel destination={safeReturnPath((await searchParams).next)} />;
}
