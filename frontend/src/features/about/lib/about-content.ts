// Staff write an About page as plain text with one paragraph per line. A line with "|" becomes a card:
//   Name | Role or date | What to say about it | address of a heritage site (optional)
export type AboutCard = { title: string; label: string; text: string; site?: string };

export function aboutContent(content: string) {
  const paragraphs: string[] = [];
  const cards: AboutCard[] = [];
  for (const line of content.split('\n').map(text => text.trim()).filter(Boolean)) {
    const [title, label, text, site] = line.split('|').map(part => part.trim());
    // Anything incomplete stays an ordinary paragraph, so no text is ever lost.
    if (title && label && text) cards.push({ title, label, text, site: site || undefined });
    else paragraphs.push(line);
  }
  return { paragraphs, cards };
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
