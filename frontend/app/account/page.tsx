import AccountDashboard from '@/features/account/components/AccountDashboard';

export const metadata = {
  title: 'Your account',
  robots: { index: false, follow: false },
};

export default function AccountPage() {
  return <AccountDashboard />;
}
