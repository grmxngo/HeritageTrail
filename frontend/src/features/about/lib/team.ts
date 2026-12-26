import { aboutContent, type AboutCard } from './about-content';
import type { AboutPage } from '@/lib/api/contracts';

/** The address of the page that names the people of the organisation. */
export const TEAM_PAGE = 'team';

/** The people on Our team, in the order that staff give them there. */
export const teamMembers = (pages: Pick<AboutPage, 'slug' | 'content'>[]) =>
  pages.filter(page => page.slug === TEAM_PAGE).map(page => aboutContent(page.content))
    .flatMap(({ cards, sections }) => [...cards, ...sections.flatMap(part => part.cards)]);

/** For a row of small portraits: photographs, or drawings while there are no photographs. The two don't mix at that size. */
export const portraitRow = (people: AboutCard[]) => {
  const pictured = people.filter(person => person.picture);
  const photographs = pictured.filter(person => !person.picture!.endsWith('.svg'));
  return photographs.length ? photographs : pictured;
};

/** The member of the team that a guide's name stands for. Staff may write the full name or only the first part. */
export const teamMember = (pages: Pick<AboutPage, 'slug' | 'content'>[], name: string) =>
  teamMembers(pages).find(person => person.title === name || person.title.startsWith(name + ' '));
