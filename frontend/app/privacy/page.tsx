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
      <PageHeader title="Privacy policy" lede="Updated December 2026" />

      <h2>What we collect</h2>
      <p>Registration requires your name, email address, occupation and password. Phone, address and organisation are optional. We keep your saved programme interests, questions and staff replies. We also store contact messages with the name and email you provide.</p>

      <h2>Invitations and email</h2>
      <p>When you send an invitation we record your account, the recipient’s address, the site, time and sending status. This history can include failed attempts. Only invite someone who wants to hear from you. The invitation includes your name and a link to the guide. Our email provider processes outgoing invitations and reply notifications. Acceptance for sending does not guarantee delivery.</p>
      <p>An unsent invitation stays in the open form during sign-in after a session expires. Cancelling that sign-in or changing accounts discards the draft.</p>
      <h2>Cookies</h2>
      <p>We use cookies for sign-in and form protection.</p>

      <h2>Your data</h2>
      <p>You can request a copy of your data or ask us to delete your account at any time by writing to us through the <Link href="/contact">contact page</Link>.</p>

      <h2>Security</h2>
      <p>The membership database stores salted password hashes. The installation can also generate a separate initial administrator credential for the operator.</p>
    </article>
  );
}
