// Privacy policy. Static text; the contact page is linked for data requests.
import Link from 'next/link';
import PageHeader from '@/components/ui/PageHeader';

export const metadata = {
  title: 'Privacy policy',
  description: 'How HeritageTrail handles member information, cookies and account data.',
  alternates: { canonical: '/privacy' },
};

export default function PrivacyPage() {
  return (
    <article className="reading">
      <PageHeader eyebrow="Legal" title="Privacy policy" lede="Last updated: November 2026" />

      <h2>What we collect</h2>
      <p>When you register an account, we store your name, email address, and any optional details you provide (phone, address, occupation, organisation). We use this to manage your membership and send you event information you have asked for.</p>

      <h2>What we do not collect</h2>
      <p>We do not use tracking cookies, analytics services, or third-party advertising. We do not sell or share your personal data with any external organisation.</p>

      <h2>Your data</h2>
      <p>You can request a copy of your data or ask us to delete your account at any time by writing to us through the <Link href="/contact">contact page</Link>.</p>

      <h2>Security</h2>
      <p>Passwords are stored as salted hashes (PBKDF2, the password hasher built into ASP.NET Core). We never store your password in plain text.</p>
    </article>
  );
}
