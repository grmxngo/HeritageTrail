import credits from '../../../../../shared/media-credits.json';
import films from '../site-films.json';

export function filmDetails(path: string) {
  if (!Object.hasOwn(films, path)) return;
  const { author, license, licenseUrl, source } = credits[path as keyof typeof films];
  return { ...films[path as keyof typeof films], author, license, licenseUrl, source };
}
