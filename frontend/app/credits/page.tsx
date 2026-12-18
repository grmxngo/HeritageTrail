import Link from 'next/link';
import PageHeader from '@/components/ui/PageHeader';
import credits from '../../../shared/media-credits.json';
import sites from '../../../backend/src/HeritageTrail.Web/Content/Seed/sites.json';
import references from './references.json';
import styles from './page.module.css';

export const metadata = {
  title: 'Sources & credits',
  alternates: { canonical: '/credits' },
};

// Credits describe the original collection, including sources for subsequently edited sites.
const sourcesBySlug: Record<string, string> = references;
const groups = [
  ...sites.map(({ Slug: slug, Name: name }) => ({
    id: slug, name, reference: sourcesBySlug[slug], prefix: '/images/sites/' + slug + '/', href: '/sites/' + slug,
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
      <p>Photographs and films come from Wikimedia Commons. Images have been resized or cropped for display. The site pages identify excerpts and English tracks. Silent excerpts have been trimmed, resized and encoded without audio. Each excerpt and its poster retain the source licence.</p>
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
