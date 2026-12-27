// Contact us (/contact): the message form, then the phone, email and address of the office.
// The admin edits the details. Until they have been saved once the API answers 404, and the form stands alone.
import Details, { type Detail } from '@/components/stage/Details';
import ContactForm from '@/features/contact/components/ContactForm';
import styles from '@/features/contact/components/ContactPage.module.css';
import type { ContactInfo } from '@/lib/api/contracts';
import { ApiError } from '@/lib/api/http';
import { getCachedContactInfo } from '@/lib/api/server-cache';

export const metadata = {
  title: 'Contact us',
  description: 'Get in touch with the HeritageTrail team about heritage sites, programmes, or your account.',
  alternates: { canonical: '/contact' },
};

export const dynamic = 'force-dynamic';

export default async function ContactPage() {
  // A 404 means "not saved yet": the page still works with the form alone. Any other failure is an error.
  const info = await getCachedContactInfo().catch((error: unknown): ContactInfo | null => {
    if (error instanceof ApiError && error.status === 404) return null;
    throw error;
  });

  return (
    <div className={styles.page}>
      <header className="page-header"><h1>Contact us</h1></header>
      <section aria-label="Write to us"><ContactForm mailConfigured={info?.mailConfigured} /></section>
      <section aria-label="Contact details">
        {info ? <Details items={[
          ...(info.phone ? [['Phone', <a key="phone" href={'tel:' + info.phone.replace(/[^+\d]/g, '')}>{info.phone}</a>] satisfies Detail] : []),
          ['Email', <a key="email" href={'mailto:' + info.email}>{info.email}</a>],
          ['Address', <>{info.address}{info.note && <small>{info.note}</small>}</>],
        ]} /> : <p>We’re updating our office details. Please use the form.</p>}
      </section>
    </div>
  );
}
