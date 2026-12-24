import AuthFrame from '@/features/auth/components/AuthFrame';
import ResetPasswordPanel from '@/features/auth/components/ResetPasswordPanel';

export const metadata = {
  title: 'Choose a new password',
  robots: { index: false, follow: false },
  referrer: 'no-referrer' as const,
};

// Opened from the link in the mail. The code stands after the # sign, so only the browser sees it.
export default function Page() {
  return <AuthFrame><ResetPasswordPanel /></AuthFrame>;
}
