import Link from 'next/link';
import PageHeader from '@/components/ui/PageHeader';
import collection from './collection.json';
import styles from './page.module.css';

export const metadata = {
  title: 'Sources & credits',
  alternates: { canonical: '/credits' },
};

export default function Credits() {
  return (
    <div className="reading">
      <PageHeader title="Sources & credits" />
      <p>Image credits for the heritage collection. Photographs from Wikimedia Commons are resized and cropped to fit the page. Each image retains the licence linked below.</p>
      {collection.map(({ slug, name, reference, photos }) => (
        <section key={slug} id={slug} className={styles.group}>
          <h2><Link href={'/sites/' + slug} prefetch={false}>{name}</Link></h2>
          {reference && <a href={reference}>Historical reference ↗</a>}
          <ol>
            {photos.map(({ author, url, license, terms }) => (
              <li key={url}>
                <a href={url}>{decodeURIComponent(url.split('File:')[1]).replaceAll('_', ' ')}</a>
                {' · '}{author}{' · '}{terms ? <a href={terms}>{license}</a> : license}
              </li>
            ))}
          </ol>
        </section>
      ))}
    </div>
  );
}
