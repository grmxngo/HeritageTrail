async function jsonGet(url) {
  const response = await fetch(url, { signal: AbortSignal.timeout(10000) });
  if (!response.ok) throw new Error(`${url}: HTTP ${response.status}`);
  return response.json();
}

// Catch the exact public text written by the integration test. IDs in URLs and
// media names, and ordinary editorial words such as "fixture", are legitimate.
function isStackFixture(text) {
  return /^(?:Updated by the organisation )?[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}$/i.test(text?.trim());
}

export async function allSites(api) {
  const items = [];
  for (let page = 1; ; page++) {
    const result = await jsonGet(api + '/api/v1/sites?pageSize=50&page=' + page);
    items.push(...result.items);
    if (items.length === result.total) return items;
    if (!result.items.length || items.length > result.total) throw new Error('Inconsistent site pagination');
  }
}

export async function contentContract(api) {
  const [sites, eventPage, gallery, about] = await Promise.all([
    allSites(api), jsonGet(api + '/api/v1/events?all=true'), jsonGet(api + '/api/v1/gallery'), jsonGet(api + '/api/v1/about'),
  ]);
  const events = eventPage.items;
  if (![sites, events, gallery, about].every(Array.isArray)) throw new Error('Unexpected content API response shape');
  const issues = [];
  for (const [name, list] of Object.entries({ sites, events, gallery, about })) if (!list.length) issues.push({ resource: name, reason: 'No content to assess' });
  const site = sites.find(s => !s.isAssociated) ?? sites[0], event = events[0];
  if (!site?.slug || !event?.slug) throw new Error('Missing representative site/programme');
  for (const item of sites) {
    const detail = await jsonGet(`${api}/api/v1/sites/${item.slug}`);
    for (const field of ['name', 'location', 'historicalBackground', 'architectureSignificance', 'culturalBackground', 'images']) {
      if (!detail[field]?.length) issues.push({ resource: item.slug, field, reason: 'Required heritage content missing' });
    }
  }
  for (const site of sites) {
    if (!site.coverImage || !site.images?.includes(site.coverImage))
      issues.push({ resource: site.slug, reason: 'Cover missing from the published photographs' });
  }
  for (const event of events) {
    if (!event.venue?.trim() || !event.description?.trim() || !event.itinerary?.some(step => step.trim()))
      issues.push({ resource: event.slug, reason: 'Programme missing venue, description or itinerary' });
    const close = Date.parse(event.registrationClosesAt);
    const start = Date.parse(event.startDate);
    if (!(Date.parse(event.endDate) > start) || close !== Date.parse(event.meetingDate ?? event.startDate) ||
        (event.meetingDate && close >= start))
      issues.push({ resource: event.slug, reason: 'Inconsistent programme times' });
  }
  for (const page of about) {
    const detail = await jsonGet(`${api}/api/v1/about/${page.slug}`);
    if (isStackFixture(detail.content)) issues.push({ resource: page.slug, reason: 'Test content in About' });
  }
  for (const photo of gallery) {
    if (!photo.refId && photo.refUrl) issues.push({ gallery: photo.id, reason: 'Unlinked photo has a destination' });
    if (isStackFixture(photo.caption)) issues.push({ resource: photo.id, reason: 'Test caption in Gallery' });
  }
  for (const g of gallery.filter(g => g.refId)) {
    const target = (g.refType === 'event' ? events : sites).find(x => x.id === g.refId);
    const expected = target ? `/${g.refType === 'event' ? 'events' : 'sites'}/${target.slug}` : null;
    if (!expected || g.refUrl !== expected) issues.push({ gallery: g.id, refId: g.refId, expected, actual: g.refUrl });
  }
  return { issues, sites: sites.length, about: about.length };
}
