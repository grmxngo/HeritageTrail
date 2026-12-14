import Link from 'next/link';
// Contact Us page (the brief: "Contact Us page must be designed"): the message form and the office details.
// The details are edited by the admin. Until they have been saved once the API answers 404, and the form stands alone.

import styles from './page.module.css';
import { ApiError } from '@/lib/api/http';
import { getCachedContactInfo } from '@/lib/api/server-cache';
import type { ContactInfo } from '@/lib/api/contracts';
import ContactForm from '@/features/contact/components/ContactForm';
import PageHeader from '@/components/ui/PageHeader';

export const metadata = {
  title: 'Contact us',
  description: 'Get in touch with the HeritageTrail team about heritage sites, programmes, or your account.',
  alternates: { canonical: '/contact' },
};

export const dynamic = 'force-dynamic';

export default async function ContactPage() {
  // A 404 means "not saved yet" — the page still works with the form alone; any other failure is an error.
  const info: ContactInfo | null = await getCachedContactInfo().catch((error: unknown) => {
    if (error instanceof ApiError && error.status === 404) return null;
    throw error;
  });

  return (
    <div className="reading">
      <PageHeader eyebrow="Contact us" title="Contact us" lede="Send a message without signing in. We’ll reply by email." />

      <p>Want to keep a history of questions and replies? <Link href="/account">Ask from your account</Link>.</p>
      <div className={styles.layout}>
        <ContactForm />

        <div className={styles.details}>
          <p className="eyebrow">Office</p>
          <div className={styles.address}>
            {info ? (
              <>
                <p>{info.address}</p>
                <p>{info.phone}</p>
                <p>{info.email}</p>
                {info.note ? <p className={styles.email}>{info.note}</p> : null}
              </>
            ) : (
              <p>We're updating our office details. Please use the form.</p>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}
