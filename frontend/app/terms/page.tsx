// Terms of use. Static text; the only dynamic link is to the contact page.
import Link from 'next/link';
import PageHeader from '@/components/ui/PageHeader';

export const metadata = {
  title: 'Terms of use',
  description: 'Terms governing use of HeritageTrail site guides, programmes, photography and member accounts.',
  alternates: { canonical: '/terms' },
};

export default function TermsPage() {
  return (
    <article className="reading">
      <PageHeader title="Terms of use" lede="Updated December 2026" />

      <h2>Using this site</h2>
      <p>HeritageTrail provides information about heritage sites and programmes for educational and planning purposes. Content is provided in good faith but may change; always confirm details with the site or venue before travelling.</p>

      <h2>Member accounts</h2>
      <p>Registration is free. Members can register interest in events, raise queries and invite friends by mail. You are responsible for keeping your login details secure.</p>

      <h2>Photography and film</h2>
      <p>Photographs and films on this site are presented for educational purposes as part of the HeritageTrail programme. Check the <Link href="/credits">source and licence for each item</Link> before reuse. Some works are in the public domain. Others require attribution or additional conditions. If you are a rights holder and have a question about material we show, please contact us.</p>

      <h2>Contact</h2>
      <p>Questions about these terms? <Link href="/contact">Contact us</Link>.</p>
    </article>
  );
}
