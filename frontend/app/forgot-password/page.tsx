import AuthFrame from '@/features/auth/components/AuthFrame';
import ForgotPasswordPanel from '@/features/auth/components/ForgotPasswordPanel';

export const metadata = {
  title: 'Forgot password',
  robots: { index: false, follow: false },
};

// Asks for a link by mail that opens /reset-password.
export default function Page() {
  return <AuthFrame><ForgotPasswordPanel /></AuthFrame>;
}
