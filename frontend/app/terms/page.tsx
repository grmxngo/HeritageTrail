// Terms of use. Static text; the only dynamic link is to the contact page.
import PageHeader from '@/components/ui/PageHeader';

export const metadata = {
  title: 'Terms of use',
  description: 'Terms governing use of HeritageTrail site guides, programmes, photography and member accounts.',
  alternates: { canonical: '/terms' },
};

export default function TermsPage() {
  return (
    <article className="reading policy">
      <PageHeader title="Terms of use" lede="Updated December 2026" />

      <h2>Using this site</h2>
      <p>HeritageTrail provides information about heritage sites and programmes for educational and planning purposes. Content is provided in good faith but may change; always confirm details with the site or venue before travelling.</p>

      <h2>Member accounts</h2>
      <p>Registration is free. Members can reserve one place per programme while places remain. Cancel before registration closes to release your place. Venue admission may require a separate ticket. Members can ask questions and invite friends by email. You are responsible for keeping your login details secure.</p>

      <h2>Photography and film</h2>
      <p>Photographs and films are shown for educational use. Some are in the public domain and others carry licence conditions, so <a href="/contact">ask us</a> for the source before reusing one.</p>

      <h2>Contact</h2>
      <p>Questions about these terms? <a href="/contact">Contact us</a>.</p>
    </article>
  );
}
