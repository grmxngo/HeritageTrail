import RegistrationPanel from '@/features/auth/components/RegistrationPanel';
import { safeReturnPath } from '@/features/auth/lib/auth-return';

export default async function Page({ searchParams }: {
  searchParams: Promise<{ next?: string | string[] }>;
}) {
  const { next } = await searchParams;
  const destination = safeReturnPath(typeof next === 'string' ? next : null);
  return <RegistrationPanel destination={destination} />;
}
