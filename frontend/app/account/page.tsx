import AccountDashboard from '@/features/account/components/AccountDashboard';

// Member account (/account). It is private, so search engines are told not to list it.
export const metadata = {
  title: 'Your account',
  robots: { index: false, follow: false },
};

export default function AccountPage() {
  return <AccountDashboard />;
}
