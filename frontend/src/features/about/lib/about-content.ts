// Staff write an About page as plain text with one paragraph per line. Some lines have a form of their own:
//   ## Heading | photograph                                      starts a section; the photograph is optional
//   Name | Fact                                                  a fact to look up
//   Title | Role or date | Text | site address | picture         a card; the last two are optional
export type AboutCard = { title: string; label: string; text: string; site?: string; picture?: string };
export type AboutText = { paragraphs: string[]; facts: [name: string, value: string][]; cards: AboutCard[] };
export type AboutSection = AboutText & { id: string; title: string; photo?: string };

/** The text before the first heading, then the sections. */
export function aboutContent(content: string): AboutText & { sections: AboutSection[] } {
  const intro: AboutText = { paragraphs: [], facts: [], cards: [] };
  const sections: AboutSection[] = [];
  for (const line of content.split('\n').map(text => text.trim()).filter(Boolean)) {
    const heading = /^##\s*([^|]*[^|\s])\s*(?:\|(.*))?$/.exec(line);
    if (heading) {
      sections.push({ id: 'part-' + (sections.length + 1), title: heading[1], photo: heading[2]?.trim() || undefined, paragraphs: [], facts: [], cards: [] });
      continue;
    }
    const part = sections.at(-1) ?? intro;
    const fields = line.split('|').map(field => field.trim());
    const [title, label, text, site, picture] = fields;
    // Anything incomplete stays an ordinary paragraph, so no text is ever lost.
    if (title && label && text) part.cards.push({ title, label, text, site: site || undefined, picture: picture || undefined });
    else if (title && label && fields.length === 2) part.facts.push([title, label]);
    else part.paragraphs.push(line);
  }
  return { ...intro, sections };
}

// These two introduce the organisation, so they come first. The others keep the order set by the API.
const opening = ['what-we-do', 'read-about-us'];

/** The About pages in reading order. Each page ends with a link to the one after it. */
export const aboutOrder = <T extends { slug: string }>(pages: T[]) => [
  ...opening.flatMap(slug => pages.filter(page => page.slug === slug)),
  ...pages.filter(page => !opening.includes(page.slug)),
];

/** The key of an About page's photograph, the same on every page. */
export const aboutKey = (slug: string) => 'about/' + slug;
