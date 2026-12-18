import Link from 'next/link';
import PageHeader from '@/components/ui/PageHeader';
import credits from '../../../shared/media-credits.json';
import collection from './collection.json';
import styles from './page.module.css';

export const metadata = {
  title: 'Sources & credits',
  alternates: { canonical: '/credits' },
};

const groups = [
  ...collection.map(({ slug, name, reference }) => ({
    id: slug, name, reference, prefix: '/images/sites/' + slug + '/', href: '/sites/' + slug,
  })),
  { id: 'programmes', name: 'Programme posters', prefix: '/images/events/', href: '/events', reference: null },
  { id: 'organisation', name: 'About us', prefix: '/images/about/', href: '/about', reference: null },
  { id: 'films', name: 'Films', prefix: '/videos/', href: null, reference: null },
];

const sources = Object.entries(credits).map(([path, credit]) => ({
  ...credit, paths: [path, ...Object.keys(credit.derivatives)],
}));

export default function Credits() {
  return (
    <div className="reading">
      <PageHeader title="Sources & credits" />
      <p>Photographs and films come from Wikimedia Commons. Images have been resized or cropped for display. Film excerpts and captions are identified on the site pages.</p>
      {groups.map(({ id, name, href, reference, prefix }) => (
        <section key={id} id={id} className={styles.group}>
          <h2>{href ? <Link href={href} prefetch={false}>{name}</Link> : name}</h2>
          {reference && <a href={reference}>Historical reference ↗</a>}
          <ol>
            {sources.filter(item => item.paths.some(path => path.startsWith(prefix))).map(({ author, source, license, licenseUrl }) => (
              <li key={source}>
                <a href={source}>{decodeURIComponent(source.split('File:')[1]).replaceAll('_', ' ')}</a>
                {' · '}{author}{' · '}{licenseUrl ? <a href={licenseUrl}>{license}</a> : license}
              </li>
            ))}
          </ol>
        </section>
      ))}
    </div>
  );
}
