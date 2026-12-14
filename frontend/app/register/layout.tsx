// Server layout for /register. It exists only to set the browser-tab title (a client component cannot export
// metadata, so the small server wrapper next to it does).
export const metadata = {
  title: 'Register',
  robots: { index: false, follow: false },
};

export default function RegisterLayout({ children }: { children: React.ReactNode }) {
  return children;
}
