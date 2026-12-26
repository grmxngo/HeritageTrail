import type { ReactNode } from 'react';
import Details from '@/components/stage/Details';
import Years from '@/components/stage/Years';
import PublicationImage from '@/components/ui/PublicationImage';
import type { Site } from '@/lib/api';
import { imageProps } from '@/lib/media';
import { siteKey } from '@/features/sites/lib/stage-photos';
import { sitePhotos } from '@/features/sites/lib/site-photos';
import type { AboutCard, AboutSection, AboutText } from '../lib/about-content';
import Portrait from './Portrait';
import styles from './AboutParts.module.css';

type Parts = { sections: AboutSection[]; sites: Site[] };

const siteOf = (card: AboutCard, sites: Site[]) => sites.find(site => site.slug === card.site);

function Photo({ src, sizes }: { src: string; sizes: string }) {
  return <span className={styles.photo}><PublicationImage {...imageProps(src)} alt="" fill sizes={sizes} /></span>;
}

const paragraphsOf = (part: AboutText) => part.paragraphs.map((text, at) => <p key={at}>{text}</p>);

/** The text of one part: paragraphs, facts, then its cards along a line. A card brings its own photograph. */
export function TextPart({ part, sites, ordered }: { part: AboutText; sites: Site[]; ordered: boolean }) {
  return (
    <>
      {paragraphsOf(part)}
      {part.facts.length > 0 && <Details items={part.facts} />}
      {part.cards.length > 0 && <Years ordered={ordered} items={part.cards.map(card => {
        const site = siteOf(card, sites);
        const key = site && siteKey(site.slug);
        return {
          title: card.title, label: card.label, photo: card.picture ?? key,
          text: <>{card.text}{site && <> <a href={'/sites/' + site.slug} data-photo={key}>{site.name}</a></>}</>,
        };
      })} />}
    </>
  );
}

/** Sections that each open on a photograph across the page. */
export function Chapters({ sections, sites }: Parts) {
  return sections.map(section => (
    <section key={section.id} className="chapter" id={section.id} aria-labelledby={section.id + '-title'} data-step="" data-photo={section.photo}>
      {section.photo && <header className="opening"><h2 id={section.id + '-title'}>{section.title}</h2></header>}
      <div className="text">
        {!section.photo && <h2 id={section.id + '-title'}>{section.title}</h2>}
        <TextPart part={section} sites={sites} ordered={false} />
      </div>
    </section>
  ));
}

/** Sections beside the pinned photograph. */
export function Columns({ sections, sites, ordered }: Parts & { ordered: boolean }) {
  return sections.map(section => (
    <section key={section.id} className="chapter" id={section.id} aria-labelledby={section.id + '-title'}
      {...(section.photo ? { 'data-step': '', 'data-photo': section.photo } : {})}>
      <h2 id={section.id + '-title'}>{section.title}</h2>
      <TextPart part={section} sites={sites} ordered={ordered} />
    </section>
  ));
}

/** Photograph and text side by side, changing sides from row to row. */
export function Rows({ sections, sites }: Parts) {
  return (
    <div className={styles.band}>
      {sections.map(section => (
        <section key={section.id} className={styles.row} aria-labelledby={section.id + '-title'}>
          {section.photo && <Photo src={section.photo} sizes="(max-width: 800px) 100vw, 55vw" />}
          <div>
            <h2 id={section.id + '-title'}>{section.title}</h2>
            <TextPart part={section} sites={sites} ordered={false} />
          </div>
        </section>
      ))}
    </div>
  );
}

function Band({ section, action, children }: { section: AboutSection; action?: ReactNode; children: ReactNode }) {
  return (
    <section className={styles.group} aria-labelledby={section.id + '-title'}>
      <div className="section-head"><h2 id={section.id + '-title'}>{section.title}</h2>{action}</div>
      {paragraphsOf(section)}
      {children}
    </section>
  );
}

/** The team: portrait, name, role, what the person does and the site they look after. */
export function People({ sections, sites }: Parts) {
  return (
    <div className={styles.band}>
      {sections.map(section => (
        <Band key={section.id} section={section}>
          <ul className={styles.people}>
            {section.cards.map(card => {
              const site = siteOf(card, sites);
              return (
                <li key={card.title}>
                  <Portrait name={card.title} picture={card.picture} />
                  <div>
                    <h3>{card.title}</h3>
                    <strong>{card.label}</strong>
                    <p>{card.text}</p>
                    {site && <a className="text-link" href={'/sites/' + site.slug}>{site.name}</a>}
                  </div>
                </li>
              );
            })}
          </ul>
          {section.facts.length > 0 && <Details items={section.facts} />}
        </Band>
      ))}
    </div>
  );
}

/** Groups with a photograph each. Facts are ways to help, so they come with the way to write to us. */
export function Groups({ sections, sites }: Parts) {
  return (
    <div className={styles.band}>
      {sections.map(section => (
        <Band key={section.id} section={section} action={section.facts.length > 0 && <a className="text-link" href="/contact">Send a message</a>}>
          {section.cards.length > 0 && <ul className={styles.cards}>
            {section.cards.map(card => {
              const site = siteOf(card, sites);
              const photo = card.picture ?? (site && sitePhotos(site)[0]?.src);
              return (
                <li key={card.title}>
                  {photo && <Photo src={photo} sizes="(max-width: 800px) 100vw, 46vw" />}
                  <h3>{card.title}</h3>
                  <strong>{card.label}</strong>
                  <p>{card.text}</p>
                </li>
              );
            })}
          </ul>}
          {section.facts.length > 0 && <Details items={section.facts} />}
        </Band>
      ))}
    </div>
  );
}
