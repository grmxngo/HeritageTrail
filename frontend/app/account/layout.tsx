// Server layout for /account. It exists only to set the browser-tab title: a client component cannot export
// metadata, so the small server wrapper next to it does.
export const metadata = {
  title: 'Your account',
  robots: { index: false, follow: false },
};

export default function AccountLayout({ children }: { children: React.ReactNode }) {
  return children;
}
