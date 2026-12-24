// Privacy policy. Static text; the contact page is linked for data requests.
import PageHeader from '@/components/ui/PageHeader';

export const metadata = {
  title: 'Privacy policy',
  description: 'How HeritageTrail handles member information, cookies and account data.',
  alternates: { canonical: '/privacy' },
};

export default function PrivacyPage() {
  return (
    <article className="reading policy">
      <PageHeader title="Privacy policy" lede="Updated December 2026" />

      <h2>What we collect</h2>
      <p>Registration requires your name, email address, occupation and password. Phone, address and organisation are optional. We keep your saved programme interests, questions and staff replies. We also store contact messages with the name and email you provide.</p>

      <h2>Invitations and email</h2>
      <p>When you invite a friend, the message carries your name and a link to the guide. We keep a record of it in your account, with the friend’s address, the place and the date, so please invite only people who would like to hear from you. Our email provider delivers these invitations, our replies to your questions and the links for choosing a new password.</p>
      <h2>Cookies</h2>
      <p>One cookie keeps you logged in, and others protect our forms against misuse. We do not use cookies for advertising or to follow you to other websites.</p>

      <h2>Your data</h2>
      <p>You can request a copy of your data or ask us to delete your account at any time by writing to us through the <a href="/contact">contact page</a>.</p>

      <h2>Security</h2>
      <p>Your password is stored in a form that nobody can read, not even our own team. If you forget it, we send you a link to choose a new one, and changing it logs you out on every other device.</p>
    </article>
  );
}
