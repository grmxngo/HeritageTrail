import { FIELD_LIMITS } from '@/lib/field-limits';

// The words go to Heritage Sites, the page that finds and filters.
export default function HomeSearch() {
  return (
    <form action="/sites" method="GET" role="search" className="search">
      <label className="sr-only" htmlFor="home-search">Search heritage sites</label>
      <input id="home-search" type="search" name="q" maxLength={FIELD_LIMITS.sites.q} placeholder="Search a place or country" />
      <button type="submit">Search</button>
    </form>
  );
}
