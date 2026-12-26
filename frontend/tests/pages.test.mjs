import test, { after, beforeEach, mock } from 'node:test';
import assert from 'node:assert/strict';
import { createRequire, registerHooks } from 'node:module';
import React from 'react';
import { renderToReadableStream } from 'react-dom/server';

// Render the actual route components. Next normally supplies the JSX runtime,
// CSS modules and router. Browser tests cover styles, effects and navigation.
const require = createRequire(import.meta.url);
globalThis.React = React;
const styles = registerHooks({
  load(url, context, next) {
    if (url.endsWith('.module.css')) return { format: 'commonjs', source: 'module.exports = {}', shortCircuit: true };
    return next(url, context);
  },
});
// Pages ask for the login cookie. Outside a request there is none.
const headers = require.resolve('next/headers');
require(headers);
require.cache[headers].exports = { cookies: async () => ({ get: () => undefined, has: () => false }) };
const { AppRouterContext } = require('next/dist/shared/lib/app-router-context.shared-runtime');
const { PathnameContext, SearchParamsContext } = require('next/dist/shared/lib/hooks-client-context.shared-runtime');

const site = {
  id: 's1', slug: 'hill-fort', name: 'Hill Fort', location: 'York', category: 'Forts',
  historicalBackground: 'A Roman   outpost.', architectureSignificance: 'Stone walls.',
  images: ['/images/sites/hill-fort/img0.jpg'], facts: ['Open daily'], timeline: [],
};
const walk = {
  id: 'w1', slug: 'city-walk', type: 'walk', title: 'City walk', siteId: site.id,
  description: 'Walk the walls.', venue: 'East gate', timeZone: 'UTC',
  startDate: '2099-03-02T11:00Z', endDate: '2099-03-02T12:00Z', itinerary: ['Meet at the gate'],
};

let routes;
beforeEach(() => {
  transport.mock.resetCalls();
  routes = {
    '/sites': { items: [site], total: 1, pageSize: 10 },
    '/categories': [{ id: 'c1', name: 'Forts' }],
    '/events': { items: [walk] },
    '/gallery/related': [],
  };
});
const transport = mock.method(globalThis, 'fetch', async url => {
  const path = new URL(url).pathname.slice('/api/v1'.length);
  const data = routes[path];
  assert.ok(data, 'Unhandled request ' + path);
  if (data instanceof Response) return data;
  const params = new URL(url).searchParams;
  if (params.get('directory') === 'true') return Response.json({ ...data, categories: routes['/categories'] });
  if (params.get('guide') === 'true') return Response.json({ site: data, events: routes[path + '/events'], related: [] });
  return Response.json(data);
});
after(() => {
  transport.mock.restore();
  styles.deregister();
  delete globalThis.React;
});

async function render(path, searchParams = {}, slug) {
  const page = require('../app/' + path + 'page.tsx').default;
  const content = await page({ params: Promise.resolve({ slug }), searchParams: Promise.resolve(searchParams) });
  return markup(content, '/' + path.replace('[slug]', slug).replace(/\/$/, ''), searchParams);
}

async function markup(content, pathname, searchParams = {}) {
  const tree = React.createElement(AppRouterContext.Provider, { value: {} },
    React.createElement(PathnameContext.Provider, { value: pathname },
      React.createElement(SearchParamsContext.Provider, { value: new URLSearchParams(searchParams) }, content)));
  const html = await new Response(await renderToReadableStream(tree)).text();
  return html.replaceAll('<!-- -->', '');
}

test('home keeps a usable directory and explains an empty calendar without rendering cards', async () => {
  const html = await render('');
  assert.match(html, /href="\/events\/city-walk"/);
  assert.match(html, /href="\/sites\/hill-fort"/);
  routes['/sites'] = { total: 0, items: [], suggestions: [] };
  routes['/events'] = { items: [] };
  const empty = await render('');
  assert.match(empty, /No sites available[\s\S]*id="programmes-title"/);
  assert.match(empty, /No upcoming programmes/);
  assert.doesNotMatch(empty, /href="\/events\//);
});

test('the homepage opens with the cover that staff chose', async () => {
  const photo = 'https://images.example.test/staff.webp';
  const lead = { ...site, slug: 'alhambra', images: [site.images[0], photo], coverImage: photo };
  routes['/sites'] = { items: [lead], total: 1, pageSize: 10 };
  const html = await render('');
  assert.match(html.match(/<img[^>]*>/)[0], /src="https:\/\/images.example.test\/staff.webp"/);
  assert.match(html, /href="\/sites\/alhambra"/);
});

test('removing a featured site keeps distinct live links even in a small catalogue', async () => {
  const retained = { ...site, id: 's2', slug: 'petra', name: 'Petra' };
  routes['/sites'] = { items: [site, retained], total: 2, pageSize: 10 };
  routes['/events'] = { items: [] };
  const html = await render('');
  assert.doesNotMatch(html, /alhambra|colosseum|angkor-wat/);
  for (const slug of ['hill-fort', 'petra']) {
    assert.equal(html.split('href="/sites/' + slug + '"').length - 1, 1);
  }
});

test('a guide opens a chapter on a photograph only while the place has another one', async () => {
  routes['/sites/hill-fort/events'] = [];
  for (const [count, openings] of [[0, 0], [1, 0], [2, 1], [3, 2], [5, 3]]) {
    const images = Array.from({ length: count }, (_, at) => `/images/sites/hill-fort/p${at}.jpg`);
    routes['/sites/hill-fort'] = { ...site, images, coverImage: images[0], culturalBackground: 'A yearly fair.' };
    const html = await render('sites/[slug]/', {}, site.slug);
    assert.equal(html.split('class="opening"').length - 1, openings, count + ' photographs');
    for (const id of ['history', 'architecture', 'culture', 'visit']) assert.equal(html.split(`id="${id}-title"`).length - 1, 1);
  }
});

test('the homepage shows the places staff chose in their order, then others by name', async () => {
  const place = (slug, homePlace) => ({ ...site, id: slug, slug, name: slug, homePlace });
  routes['/sites'] = { items: [place('aa'), place('bb', 3), place('cc'), place('dd', 1), place('ee')], total: 5, pageSize: 10 };
  routes['/events'] = { items: [] };
  const html = await render('');
  const shown = [...html.matchAll(/href="\/sites\/(\w+)"/g)].map(match => match[1]);
  assert.deepEqual([...new Set(shown)], ['dd', 'bb', 'aa', 'cc']);
});

test('a photograph too small for the whole page stays in the row of photographs', async () => {
  const images = [0, 2, 3, 4].map(at => `/images/sites/kinkaku-ji/img${at}.jpg`);
  routes['/sites/kinkaku-ji'] = { ...site, slug: 'kinkaku-ji', images, coverImage: images[2], culturalBackground: 'Tea.' };
  routes['/sites/kinkaku-ji/events'] = [];
  const html = await render('sites/[slug]/', {}, 'kinkaku-ji');
  assert.equal(html.split('class="opening"').length - 1, 2);
  assert.match(html, /The remains of the Golden Pavilion after the 1950 fire/);
});

const archived = { ...walk, id: 'old', slug: 'old', startDate: '2020-01-01T10:00Z', endDate: '2020-01-01T11:00Z' };
const live = { ...walk, id: 'live', slug: 'live', startDate: archived.startDate };

test('home and events put future dates first and still show a live programme', async () => {
  routes['/events'] = { items: [archived, live, walk] };
  for (const path of ['', 'events/']) {
    const html = await render(path);
    assert.match(html, /href="\/events\/city-walk"[\s\S]*href="\/events\/live"/);
    assert.match(html, /Happening now/i);
    assert.doesNotMatch(html, /No upcoming programmes/);
    assert.match(html, /href="\/events\/live"[\s\S]*href="\/events\/old"/);
  }
});

test('the homepage gives the large photograph to the nearest programme to come, or to none', async () => {
  const later = { ...walk, id: 'later', slug: 'later', title: 'Later walk', startDate: '2099-05-01T10:00Z', endDate: '2099-05-01T11:00Z' };
  const off = { ...walk, id: 'off', slug: 'off', title: 'Called off', startDate: '2098-01-01T10:00Z', endDate: '2098-01-01T11:00Z', cancelled: true };
  const line = /Next programme<\/b>[\s\S]*?<span class="name">([^<]+)</;
  routes['/events'] = { items: [later, off, archived, live, walk] };
  assert.equal(line.exec(await render(''))?.[1], walk.title);
  routes['/events'] = { items: [off, archived, live] };
  assert.doesNotMatch(await render(''), /Next programme/);
  routes['/events'] = new Response(null, { status: 503 });
  assert.doesNotMatch(await render(''), /Next programme/);
});

test('the people on Our team stand on the homepage and beside the programme they lead', async t => {
  // The website keeps the About pages for a minute, so each new text needs a later clock.
  t.mock.timers.enable({ apis: ['Date'], now: Date.now() + 120_000 });
  routes['/contact'] = { email: 'desk@example.test' };
  const about = [{ id: 't', slug: 'team', title: 'Our team', content: 'Who works here.\nSophal Chea | Guide | Leads the walk. | petra | /brand/people/sophal-chea.jpg\nLinh Doan | Editor | Edits. | | /brand/people/linh.svg\nAn Other | Editor | Edits.' }];
  routes['/events'] = { items: [{ ...walk, guideName: 'Sophal' }] };
  routes['/events/' + walk.slug] = { ...walk, guideName: 'Sophal' };
  routes['/about'] = about;
  const home = await render('');
  assert.match(home, /href="\/about\/team"[^>]*>[\s\S]*?sophal-chea\.jpg[\s\S]*?Our team/);
  assert.doesNotMatch(home, /linh\.svg/, 'a drawing does not stand among photographs');
  assert.match(await render('events/[slug]/', {}, walk.slug), /<dt>Guide<\/dt><dd>[\s\S]*?sophal-chea\.jpg[\s\S]*?Sophal Chea/);
  const reads = () => transport.mock.calls.filter(({ arguments: [url] }) => /v1\/(about|contact)$/.test(String(url))).length;
  assert.equal(reads(), 2, 'two pages share one reading of the About pages and the contact details');
  t.mock.timers.tick(61_000);
  // Without pictures the row is left out, and the name is printed as staff wrote it.
  routes['/about'] = [{ ...about[0], content: 'Sophal Chea | Guide | Leads the walk.' }];
  assert.doesNotMatch(await render(''), /<a[^>]*href="\/about\/team"[^>]*><span/);
  assert.match(await render('events/[slug]/', {}, walk.slug), /<dt>Guide<\/dt><dd>Sophal<\/dd>/);
  // When the API fails later, the last answer stays.
  t.mock.timers.tick(61_000);
  routes['/about'] = new Response(null, { status: 503 });
  assert.match(await render('events/[slug]/', {}, walk.slug), /<dt>Guide<\/dt><dd>Sophal<\/dd>/);
});

test('a quiet calendar keeps recent visits and scopes the notice to the active filter', async () => {
  routes['/events'] = { items: [archived] };
  assert.match(await render(''), /No upcoming programmes[\s\S]*href="\/events\/old"/);
  assert.match(await render('events/', { type: 'walk' }), /No upcoming programmes in this selection/);
  routes['/events'] = { items: [] };
  assert.match(await render('events/', { type: 'walk' }), /No events in this selection/);
});

test('a schedule failure is distinct from an empty calendar and leaves search usable', async () => {
  routes['/events'] = new Response(null, { status: 503 });
  for (const path of ['', 'events/']) {
    const html = await render(path);
    assert.match(html, /schedule is temporarily unavailable/);
    assert.doesNotMatch(html, /No upcoming programmes|No events in this selection/);
    if (!path) assert.match(html, /id="home-search"/);
  }
});

test('bad dates cannot turn into live activities or hide valid ones', async () => {
  routes['/events'] = { items: [{ ...live, endDate: 'invalid' }, walk] };
  const html = await render('');
  assert.match(html, /Some programme dates are unavailable/);
  assert.match(html, /href="\/events\/city-walk"/);
  assert.doesNotMatch(html, /Happening now/);
});

test('search preserves filters and escapes special characters on both paging links', async () => {
  routes['/sites'].total = 23;
  const html = await render('sites/', { q: 'A & B', category: 'Forts', associated: 'true', page: '2' });
  assert.equal(transport.mock.calls.length, 1);
  assert.equal(new URL(transport.mock.calls[0].arguments[0]).searchParams.get('directory'), 'true');
  const prefix = '/sites?q=A+%26+B&amp;category=Forts&amp;associated=true';
  assert.ok(html.includes('href="' + prefix + '"'));
  assert.ok(html.includes('href="' + prefix + '&amp;page=3"'));
  assert.match(html, /Page 2 of 3/);
  // The cross drops the words and keeps both filters.
  const cross = /<a[^>]*aria-label="Remove the search A &amp; B"[^>]*>/.exec(html)[0];
  assert.ok(cross.includes('href="/sites?category=Forts&amp;associated=true"'));
  // The filters are one choice: another one takes the place of the present one.
  const row = html => html.match(/<nav aria-label="Filter by category"[\s\S]*?<\/nav>/)[0];
  assert.ok(row(await render('sites/', { category: 'Forts' })).includes('href="/sites?associated=true"'));
  assert.ok(row(await render('sites/', { associated: 'true' })).includes('href="/sites?category=Forts"'));
  assert.match(html, /href="\/sites\/hill-fort"/);
});

test('overlong searches respect the API limit and empty results offer a reset', async () => {
  routes['/sites'] = { total: 0, items: [], suggestions: [] };
  const html = await render('sites/', { q: 'x'.repeat(201), page: '-1' });
  const [url] = transport.mock.calls.findLast(call => new URL(call.arguments[0]).pathname === '/api/v1/sites').arguments;
  const params = new URL(url).searchParams;
  assert.equal(params.get('q'), 'x'.repeat(200));
  assert.equal(params.has('page'), false);
  assert.match(html, /first 200 characters/);
  assert.match(html, /href="\/sites">Clear search and filters/);
  assert.doesNotMatch(html, /x{201}|Results pages/);
});

test('a search without a result repeats the question and offers the same words in every category', async () => {
  routes['/sites'] = { total: 0, items: [], suggestions: [] };
  const html = await render('sites/', { q: 'japan', category: 'Museums' });
  assert.match(html, /No sites match “japan” in Museums\./);
  assert.match(html, /href="\/sites\?q=japan">Search all sites/);
  assert.doesNotMatch(html, />0 sites/);
  assert.doesNotMatch(await render('sites/', { q: 'japan' }), /Search all sites/);
});

test('a search with a typing mistake offers the closest names', async () => {
  const offer = (...names) => { routes['/sites'] = { total: 0, items: [], suggestions: names.map(name => ({ name, slug: name.toLowerCase() })) }; };
  offer('Petra');
  assert.match(await render('sites/', { q: 'pertra' }), /Did you mean <a href="\/sites\/petra">Petra<\/a>\?/);
  offer('Petra', 'Giza', 'Bagan');
  assert.match(await render('sites/', { q: 'pertra' }), /Petra<\/a>, <a[^>]*>Giza<\/a> or <a[^>]*>Bagan<\/a>\?/);
});

test('a search for the name of a programme leads to it', async () => {
  routes['/sites'] = { total: 0, items: [], suggestions: [], programmes: [{ title: 'Temple Walk', slug: 'temple-walk' }] };
  assert.match(await render('sites/', { q: 'temple walk' }), /Programme: <a href="\/events\/temple-walk">Temple Walk<\/a>/);
});

test('other heritage locations say how they belong to the organisation', async () => {
  routes['/sites'].total = 1;
  assert.match(await render('sites/', { associated: 'true' }), /1 place linked with HeritageTrail/);
});

test('Explore lists an associated place once, outside its usual category', async () => {
  routes['/sites'].items.push({ ...site, id: 's2', name: 'Other fort', slug: 'other', images: [], isAssociated: true });
  const html = await render('explore/');
  assert.equal(html.split('href="/sites/other"').length, 2);
  assert.match(html, /Other heritage locations[\s\S]*href="\/sites\/other"/);
});

test('a guide links the venue, shows its photographs and puts upcoming walks before earlier ones', async () => {
  routes['/sites/hill-fort'] = { ...site, lat: 0, lon: -1, guideName: 'Lee' };
  routes['/sites/hill-fort/events'] = [
    { ...walk, id: 'past', slug: 'earlier', startDate: '2020-01-01T11:00Z', endDate: '2020-01-01T12:00Z' }, walk,
  ];
  const html = await render('sites/[slug]/', {}, site.slug);
  assert.deepEqual(transport.mock.calls.map(call => new URL(call.arguments[0]).pathname),
    ['/api/v1/sites/hill-fort']);
  assert.match(html, /mlat=0&amp;mlon=-1/);
  assert.match(html, /id="photographs"[\s\S]*img0\.jpg/);
  assert.match(html, /href="\/events\/city-walk"[\s\S]*href="\/events\/earlier"[\s\S]*held/);
  assert.match(html, /Invite a friend/);
  assert.doesNotMatch(html, /More forts/);
});

test('home shows only the last programme held, after the ones to come', async () => {
  const older = { ...archived, id: 'older', slug: 'older', startDate: '2019-01-01T10:00Z', endDate: '2019-01-01T11:00Z' };
  routes['/events'] = { items: [older, archived, walk] };
  const html = await render('');
  assert.match(html, /href="\/events\/city-walk"[\s\S]*href="\/events\/old"/);
  assert.doesNotMatch(html, /href="\/events\/older"/);
});

test('a programme prints the meeting, the day and the hours in venue time, with no head counts', async () => {
  routes['/events/city-walk'] = {
    ...walk, site, timeZone: 'Asia/Phnom_Penh', meetingDate: '2099-03-01T16:45Z',
    registrationClosesAt: '2099-03-01T16:45Z',
    startDate: '2099-03-01T17:00Z', endDate: '2099-03-01T18:00Z',
  };
  const html = await render('events/[slug]/', {}, walk.slug);
  assert.match(html, /Meet at[\s\S]*1 Mar 2099, 23:45/);
  assert.match(html, /Mon, 2 Mar 2099/);
  assert.match(html, /00:00 to 01:00 \(GMT\+7\)/);
  // Registration closes when the group meets, so it is not said a second time.
  assert.doesNotMatch(html, /Register by|registered|available|Group size|Next stop/);
});

test('a cancelled programme gives the reason, stays on its list and takes no registration', async () => {
  const cancelled = { ...walk, site, cancelled: true, cancelReason: 'The gate is closed for repairs.' };
  routes['/events/city-walk'] = cancelled;
  const html = await render('events/[slug]/', {}, walk.slug);
  assert.match(html, /This programme has been cancelled\.[\s\S]*The gate is closed for repairs\./);
  assert.match(html, /EventCancelled/);
  assert.doesNotMatch(html, /Register interest|Checking…|held /);
  routes['/events'] = { items: [cancelled] };
  assert.match(await render('events/'), /<h2>Cancelled<\/h2>[\s\S]*City walk[\s\S]*The gate is closed for repairs/);
  assert.doesNotMatch(await render(''), /href="\/events\/city-walk"/);
});

test('a programme without a meeting time names its venue and an earlier end of registration', async () => {
  routes['/events/city-walk'] = { ...walk, site, itinerary: ['Gate', 'Tower'], registrationClosesAt: '2099-02-27T18:00Z' };
  const html = await render('events/[slug]/', {}, walk.slug);
  assert.match(html, /Register by[\s\S]*27 Feb 2099, 18:00/);
  assert.match(html, /<dt>Venue<\/dt>[\s\S]*Gate[\s\S]*Tower/);
  // The drawing belongs to the walk at Angkor Wat only.
  assert.doesNotMatch(html, /Meet at|Drawing of the route/);
});

test('a finished programme is over before its scheduled end: registration closed, photographs without colour', async () => {
  routes['/events/city-walk'] = { ...walk, site, posterUrl: '/images/events/city-walk.jpg', finished: true };
  const html = await render('events/[slug]/', {}, walk.slug);
  assert.match(html, /Heritage walk, held .*2 Mar 2099/);
  assert.match(html, /Registration closed/);
  assert.match(html, /data-held/);
  assert.doesNotMatch(html, /<button|Google Calendar/);
});

test('a programme keeps its steps, poster and site link when the guide cannot be read', async () => {
  routes['/events/city-walk'] = { ...walk, site, posterUrl: 'https://images.example.test/walk.webp' };
  routes['/sites/hill-fort'] = new Response(null, { status: 503 });
  const html = await render('events/[slug]/', {}, walk.slug);
  assert.match(html, /href="\/sites\/hill-fort"/);
  assert.match(html, /Meet at the gate/);
  assert.match(html, /src="https:\/\/images.example.test\/walk.webp"/);
});

test('programme lists use the site photo until staff provide a poster', async () => {
  const html = await render('events/', { type: 'walk' });
  assert.match(html, /images\/thumbs\/sites\/hill-fort\/img0.webp/);
  routes['/events'] = { items: [{ ...walk, posterUrl: '/images/events/city-walk.jpg' }] };
  const updated = await render('events/');
  assert.match(updated, /images\/thumbs\/events\/city-walk.webp/);
  assert.doesNotMatch(updated, /sites\/hill-fort/);
});

test('filtered gallery prioritises one preview and loads the original only for a selected photograph', async () => {
  routes['/gallery'] = ['site', 'event', 'event'].map((refType, i) => ({
    id: String(i), refType, imageUrl: '/images/events/photo' + i + '.jpg', caption: 'Caption ' + i,
  }));
  const grid = await render('gallery/', { kind: 'event' });
  assert.doesNotMatch(grid, /Caption 0|\.jpg/);
  assert.equal(grid.match(/loading="eager"/g)?.length, 1);
  assert.equal(grid.match(/loading="lazy"/g)?.length, 1);
  const viewer = await render('gallery/', { kind: 'event', photo: '2' });
  assert.match(viewer, /src="\/backend\/images\/events\/photo2.jpg"/);
  assert.doesNotMatch(viewer, /photo1.jpg/);
  assert.match(viewer, /2 \/ 2/);
});

test('sign-in and registration preserve a public destination and discard an external one', async () => {
  for (const [path, other] of [['login/', 'register'], ['register/', 'login']]) {
    const html = await render(path, { next: '/events/city-walk' });
    assert.ok(html.includes('href="/' + other + '?next=%2Fevents%2Fcity-walk"'));
    const unsafe = await render(path, { next: '//untrusted.example' });
    assert.ok(unsafe.includes('href="/' + other + '"'));
    assert.doesNotMatch(unsafe, /untrusted/);
  }
});

test('contact keeps the form for missing office details and propagates a service failure', async () => {
  routes['/contact'] = new Response(null, { status: 404 });
  assert.match(await render('contact/'), /<form[\s\S]*updating our office/);
  routes['/contact'] = new Response(null, { status: 503 });
  await assert.rejects(render('contact/'), { status: 503 });
});

test('the sitemap keeps working sections when one listing fails and excludes member routes', async () => {
  routes['/events'] = new Response(null, { status: 503 });
  routes['/about'] = [{ slug: 'our-team', title: 'Our team', content: 'Meet the guides.' }];
  const sitemap = require('../app/sitemap.ts').default;
  const urls = (await sitemap()).map(entry => new URL(entry.url).pathname);
  assert.ok(urls.includes('/sites/hill-fort') && urls.includes('/about/our-team'));
  assert.ok(!urls.includes('/account') && !urls.includes('/events/city-walk'));
  assert.match(await render('about/'), /href="\/about\/our-team"[\s\S]*Our team[\s\S]*href="\/contact"/);
});

test('the account starts with a private loading view and no member data', async () => {
  const html = await render('account/');
  assert.match(html, /Loading your account/);
  assert.doesNotMatch(html, /Send query|Log out/);
  assert.equal(require('../app/account/page.tsx').metadata.robots.index, false);
});

test('profile metadata uses the current photo and falls back to text when staff remove it', async () => {
  const { generateMetadata } = require('../app/sites/[slug]/page.tsx');
  const params = Promise.resolve({ slug: site.slug });
  routes['/sites/hill-fort'] = site;
  const published = await generateMetadata({ params });
  assert.equal(published.description, 'A Roman outpost.');
  assert.equal(published.openGraph.images[0].url, '/backend' + site.images[0]);
  routes['/sites/hill-fort'] = { ...site, images: [], historicalBackground: '' };
  const edited = await generateMetadata({ params });
  assert.equal(edited.description, site.architectureSignificance);
  assert.equal(edited.openGraph.images, undefined);
});

test('unavailable details propagate a server error instead of reporting a missing page', async () => {
  for (const kind of ['sites', 'events']) {
    routes['/' + kind + '/missing'] = new Response(null, { status: 503 });
    await assert.rejects(render(kind + '/[slug]/', {}, 'missing'), { status: 503 });
    routes['/' + kind + '/missing'] = new Response(null, { status: 404 });
    await assert.rejects(render(kind + '/[slug]/', {}, 'missing'), /404/);
  }
});

test('every original site keeps a historical reference in the source list', () => {
  const sites = require('../../backend/src/HeritageTrail.Web/Content/Seed/sites.json');
  const references = require('../../shared/site-references.json');
  assert.deepEqual(Object.keys(references).sort(), sites.map(site => site.Slug).sort());
  for (const [slug, url] of Object.entries(references)) assert.match(url, /^https?:\/\//, slug);
});

test('the header follows the account, the footer stays the same, and the active section survives deep links', async () => {
  const nav = require('../src/components/layout/Nav.tsx').default;
  const footer = require('../src/components/layout/Footer.tsx').default;
  for (const signedIn of [true, false]) {
    const user = signedIn ? { id: '1', role: 'user', name: 'Member', email: 'member@example.test' } : null;
    const html = await markup(React.createElement(nav, { user }), '/sites/angkor-wat');
    assert.equal(html.includes('href="/account"'), signedIn);
    assert.equal(html.includes('aria-label="Account menu"'), signedIn);
    assert.equal(html.includes('href="/register"'), !signedIn);
    assert.equal(html.includes('href="/login"'), !signedIn);
    assert.match(html, /<a(?=[^>]*href="\/sites")(?=[^>]*aria-current="page")/);
  }
  const html = await markup(React.createElement(footer), '/sites/angkor-wat');
  for (const path of ['/contact', '/about', '/privacy', '/terms']) assert.ok(html.includes(`href="${path}"`), path);
  // What staff keep in the admin area: the email and the About pages.
  const filled = await markup(React.createElement(footer, {
    email: 'desk@example.test', about: [{ slug: 'our-team', title: 'Our team' }],
  }), '/sites/angkor-wat');
  for (const part of ['href="mailto:desk@example.test"', 'href="/about/our-team"']) assert.ok(filled.includes(part), part);
});

test('An About page lays out sections, facts, people and pictures from its text', async () => {
  const content = ['Who we are.', 'Founded | 2022', '## Office', 'Ana Vu | Editor | Checks dates. | hill-fort | /brand/people/ana.svg', 'Bo Le | Guide | Leads walks.',
    '## Ways to help | /images/a.jpg', 'Photographs | Recent pictures', 'Half | a | '].join('\n');
  const page = { id: 'a', slug: 'team', title: 'Our team', content, heroImage: null };
  routes['/about'] = [page];
  const team = await render('about/[slug]/', {}, 'team');
  assert.match(team, /Founded[\s\S]*2022[\s\S]*<h2[^>]*>Office<[\s\S]*people\/ana\.svg[\s\S]*Ana Vu[\s\S]*Editor[\s\S]*>BL<[\s\S]*Bo Le/);
  assert.match(team, /Half \| a \|/, 'an incomplete line stays as text');
  for (const slug of ['mission', 'supporters', 'read-about-us', 'what-we-do', 'new-page']) {
    routes['/about'] = [{ ...page, slug, heroImage: '/images/b.jpg' }];
    const html = await render('about/[slug]/', {}, slug);
    for (const part of ['Office', 'Ana Vu', 'Leads walks.', 'Ways to help', 'Recent pictures']) assert.ok(html.includes(part), slug + ' ' + part);
  }
  routes['/about'] = [{ ...page, slug: 'supporters' }];
  assert.match(await render('about/[slug]/', {}, 'supporters'), /Ways to help<\/h2><a class="text-link" href="\/contact"/);
});

test('About displays staff edits in the article, the way to the next page and the preview', async () => {
  const page = { id: 'a', slug: 'our-team', title: 'New guides', content: '\nFirst line\nSecond line', heroImage: '/brand/illustrations/fieldwork.svg' };
  routes['/about'] = [page];
  const article = await render('about/[slug]/', {}, page.slug);
  assert.match(article, /fieldwork.svg[\s\S]*New guides[\s\S]*First line[\s\S]*Second line/);
  assert.match(article, /href="\/about"/);
  const other = { ...page, id: 'b', slug: 'achievements', title: 'Later work' };
  routes['/about'] = [page, other];
  assert.match(await render('about/[slug]/', {}, page.slug), /href="\/about\/achievements"[\s\S]*Later work/);
  assert.match(await render('about/[slug]/', {}, other.slug), /href="\/about\/our-team"[\s\S]*New guides/);
  routes['/about'] = [page];
  const { generateMetadata } = require('../app/about/[slug]/page.tsx');
  const params = Promise.resolve({ slug: page.slug });
  assert.equal((await generateMetadata({ params })).openGraph.images, undefined);
  page.heroImage = '/images/about/team.jpg';
  assert.equal((await generateMetadata({ params })).openGraph.images[0].url, '/backend/images/about/team.jpg');
  routes['/about'] = [];
  assert.match(await render('about/[slug]/', {}, 'what-we-do'), /being updated/);
  await assert.rejects(render('about/[slug]/', {}, page.slug), /404/);
});

test('public policies link to a contact route and member routes stay out of search', async () => {
  for (const path of ['terms/', 'privacy/']) assert.match(await render(path), /href="\/contact"/);
  const robots = require('../app/robots.ts').default();
  for (const path of ['/account', '/login', '/register', '/backend/']) {
    assert.ok(robots.rules[0].disallow.includes(path));
  }
  assert.equal(new URL(robots.sitemap).pathname, '/sitemap.xml');
});
