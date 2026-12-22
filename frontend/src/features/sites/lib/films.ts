import films from '../site-films.json';

// Titles, captions and running notes for the films that ship with the catalogue.
export function filmDetails(path: string) {
  if (!Object.hasOwn(films, path)) return;
  return films[path as keyof typeof films];
}
