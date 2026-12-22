// The catalogue that ships with the site, in the shape the API returns it.
// Tests read it instead of repeating names or texts, so an editorial change does not break them.
import { readFileSync } from 'node:fs';

const read = path => JSON.parse(readFileSync(new URL('../../../' + path, import.meta.url), 'utf8'));
const seed = name => read('backend/src/HeritageTrail.Web/Content/Seed/' + name + '.json');
const camel = value => Array.isArray(value) ? value.map(camel)
  : value && typeof value === 'object'
    ? Object.fromEntries(Object.entries(value).map(([key, item]) => [key[0].toLowerCase() + key.slice(1), camel(item)]))
    : value;

export const sites = seed('sites').map(site => ({ id: 'id-' + site.Slug, ...camel(site) }));
export const programmes = seed('programmes').map(({ SiteSlug, Start, End, Programme }) => ({
  id: 'id-' + Programme.Slug,
  attendanceVersion: 0,
  ...camel(Programme),
  siteId: 'id-' + SiteSlug,
  startDate: '2099-03-02T' + Start + 'Z',
  registrationClosesAt: '2099-03-02T' + Start + 'Z',
  endDate: '2099-03-02T' + End + 'Z',
}));
export const timeZones = read('backend/tests/HeritageTrail.Tests/Data/time-zones.json');
export const countries = read('backend/tests/HeritageTrail.Tests/Data/countries.json');
export const fieldLimits = read('shared/contracts/fields.json');
