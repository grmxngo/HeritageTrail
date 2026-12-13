// Server layout for /login. It exists only to set the browser-tab title (a client component cannot export
// metadata, so the small server wrapper next to it does).
export const metadata = {
  title: 'Log in',
  robots: { index: false, follow: false },
};

export default function LoginLayout({ children }: { children: React.ReactNode }) {
  return children;
}
