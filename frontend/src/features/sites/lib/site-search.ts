// Builds the address of a filtered Heritage Sites list (/sites?q=…&category=…&associated=true&page=2).
// Filters that are empty or default are left out, so addresses stay short and clean.

interface SiteFilters {
  query?: string;
  category?: string;
  associated?: string;
  page?: number;
}

// Leaves out empty filters, so that the first page is simply /sites.
export function siteSearchUrl({ query, category, associated, page = 1 }: SiteFilters) {
  const params = new URLSearchParams();
  if (query) params.set('q', query);
  if (category) params.set('category', category);
  if (associated) params.set('associated', associated);
  if (page > 1) params.set('page', String(page));
  return '/sites' + (params.size ? '?' + params.toString() : '');
}
