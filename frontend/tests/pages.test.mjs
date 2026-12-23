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
  routes['/sites'] = { total: 0, items: [] };
  routes['/events'] = { items: [] };
  const empty = await render('');
  assert.match(empty, /href="\/sites">Explore heritage sites/);
  assert.match(empty, /No upcoming programmes/);
  assert.doesNotMatch(empty, /href="\/events\//);
});

test('a removed homepage source retires both crops and falls back to the retained cover', async () => {
  const photo = 'https://images.example.test/staff.webp';
  const lead = { ...site, slug: 'alhambra', images: [site.images[0], photo], coverImage: photo };
  routes['/sites'] = { items: [lead], total: 1, pageSize: 10 };
  const html = await render('');
  assert.doesNotMatch(html, /alhambra-arches|collection-heading/);
  assert.match(html, /src="https:\/\/images.example.test\/staff.webp"/);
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

const archived = { ...walk, id: 'old', slug: 'old', startDate: '2020-01-01T10:00Z', endDate: '2020-01-01T11:00Z' };
const live = { ...walk, id: 'live', slug: 'live', startDate: archived.startDate };

test('home and events put future dates first and still show a live programme', async () => {
  routes['/events'] = { items: [archived, live, walk] };
  for (const path of ['', 'events/']) {
    const html = await render(path);
    assert.match(html, /href="\/events\/city-walk"[\s\S]*href="\/events\/live"/);
    assert.match(html, /Happening now/);
    assert.doesNotMatch(html, /No upcoming programmes/);
    if (!path) assert.doesNotMatch(html, /href="\/events\/old"/);
    else assert.match(html, /href="\/events\/live"[\s\S]*href="\/events\/old"/);
  }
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
  assert.match(html, /href="\/sites\/hill-fort"/);
});

test('overlong searches respect the API limit and empty results offer a reset', async () => {
  routes['/sites'] = { total: 0, items: [] };
  const html = await render('sites/', { q: 'x'.repeat(201), page: '-1' });
  const [url] = transport.mock.calls.findLast(call => new URL(call.arguments[0]).pathname === '/api/v1/sites').arguments;
  const params = new URL(url).searchParams;
  assert.equal(params.get('q'), 'x'.repeat(200));
  assert.equal(params.has('page'), false);
  assert.match(html, /first 200 characters/);
  assert.match(html, /href="\/sites">Clear search and filters/);
  assert.doesNotMatch(html, /x{201}|Results pages/);
});

test('Explore lists an associated place once, outside its usual category', async () => {
  routes['/sites'].items.push({ ...site, id: 's2', name: 'Other fort', slug: 'other', images: [], isAssociated: true });
  const html = await render('explore/');
  assert.equal(html.split('href="/sites/other"').length, 2);
  assert.match(html, /Other heritage locations[\s\S]*href="\/sites\/other"/);
});

test('a profile links the venue, public gallery and upcoming walks before earlier visits', async () => {
  routes['/sites/hill-fort'] = { ...site, lat: 0, lon: -1, guideName: 'Lee' };
  routes['/sites/hill-fort/events'] = [
    { ...walk, id: 'past', slug: 'earlier', startDate: '2020-01-01T11:00Z', endDate: '2020-01-01T12:00Z' }, walk,
  ];
  routes['/gallery/related'] = [{ id: 'first & last', caption: 'The gate' }];
  const html = await render('sites/[slug]/', {}, site.slug);
  assert.deepEqual(transport.mock.calls.map(call => new URL(call.arguments[0]).pathname),
    ['/api/v1/sites/hill-fort', '/api/v1/gallery/related']);
  assert.match(html, /mlat=0&amp;mlon=-1/);
  assert.match(html, /gallery\?kind=site&amp;photo=first%20%26%20last/);
  assert.match(html, /href="\/events\/city-walk"[\s\S]*href="\/events\/earlier"[\s\S]*Past event/);
  assert.match(html, /Invite a friend/);
  assert.doesNotMatch(html, /More forts/);
});

test('home features just one current or upcoming walk and never promotes an archived one', async () => {
  routes['/events'] = { items: [archived, live, walk] };
  assert.equal((await render('')).match(/Featured walk/g)?.length, 1);
  routes['/events'] = { items: [archived, { ...walk, type: 'cultural' }] };
  assert.doesNotMatch(await render(''), /Featured walk/);
});

test('walks date a previous-day meeting in venue time and omit irrelevant controls', async () => {
  routes['/events/city-walk'] = {
    ...walk, site, timeZone: 'Asia/Phnom_Penh', meetingDate: '2099-03-01T16:45Z',
    registrationClosesAt: '2099-03-01T16:45Z',
    startDate: '2099-03-01T17:00Z', endDate: '2099-03-01T18:00Z',
    progress: { registered: 0, capacity: null, minimum: 1, currentStep: 0, finished: false },
  };
  const html = await render('events/[slug]/', {}, walk.slug);
  assert.match(html, /1 Mar 2099, 23:45/);
  assert.match(html, /2 Mar 2099/);
  assert.match(html, /1 hour/);
  assert.doesNotMatch(html, /Places taken|places left|No limit set|Next stop|Full itinerary|Map stop/);
});

test('a walk without a meeting time uses its own stops and finite capacity', async () => {
  routes['/events/city-walk'] = {
    ...walk, site, itinerary: ['Gate', 'Tower'],
    progress: { registered: 2, capacity: 5, minimum: 1, currentStep: 0, finished: false },
  };
  const html = await render('events/[slug]/', {}, walk.slug);
  assert.match(html, /Full itinerary/);
  assert.match(html, />3<\/strong> available/);
  assert.doesNotMatch(html, /Map stop|Meet at/);
});

test('group figures distinguish check-ins, pending registrations and free places, with bounded output', async () => {
  const progress = { registered: 5, present: 2, capacity: 6, minimum: 2, currentStep: 0, finished: false };
  routes['/events/city-walk'] = { ...walk, site, progress };
  const group = async () => (await render('events/[slug]/', {}, walk.slug))
    .match(/<section[^>]*aria-label="Group size"[^>]*>([\s\S]*?)<\/section>/)[1];
  const open = await group();
  assert.match(open, /2 checked in/);
  assert.match(open, /3 pending/);
  assert.match(open, />1<\/strong> available/);
  assert.equal(open.match(/<svg/g).length, 6);
  progress.capacity = 500;
  const large = await group();
  assert.equal(large.match(/<svg/g).length, 12);
  assert.match(large, />495<\/strong> available/);
  progress.currentStep = 1;
  const started = await group();
  assert.match(started, /3 not checked in/);
  assert.doesNotMatch(started, /pending|awaiting check-in| available/);
});

test('an unavailable gallery leaves the programme itinerary and site link intact', async () => {
  routes['/events/city-walk'] = { ...walk, site, posterUrl: 'https://images.example.test/walk.webp' };
  routes['/gallery/related'] = new Response(null, { status: 503 });
  const html = await render('events/[slug]/', {}, walk.slug);
  assert.match(html, /href="\/sites\/hill-fort"/);
  assert.match(html, /Meet at the gate/);
  assert.match(html, /src="https:\/\/images.example.test\/walk.webp"/);
  assert.doesNotMatch(html, /Related photographs/);
});

test('programme lists use the site photo until staff provide a poster', async () => {
  const html = await render('events/', { type: 'walk' });
  assert.match(decodeURIComponent(html), /thumbs\/sites\/hill-fort\/img0.webp/);
  routes['/events'] = { items: [{ ...walk, posterUrl: '/images/events/city-walk.jpg' }] };
  const updated = await render('events/');
  assert.match(decodeURIComponent(updated), /thumbs\/events\/city-walk.webp/);
  assert.doesNotMatch(updated, /hill-fort/);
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
  assert.match(await render('about/'), /href="\/about\/our-team"[\s\S]*Meet the guides/);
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

test('member links agree in the header and footer and the active section survives deep links', async () => {
  const nav = require('../src/components/layout/Nav.tsx').default;
  const footer = require('../src/components/layout/Footer.tsx').default;
  for (const signedIn of [true, false]) {
    for (const component of [nav, footer]) {
      const props = component === nav
        ? { user: signedIn ? { id: '1', role: 'user', name: 'Member', email: 'member@example.test' } : null }
        : { signedIn };
      const html = await markup(React.createElement(component, props), '/sites/angkor-wat');
      assert.equal(html.includes('href="/account"'), signedIn);
      if (component === nav) assert.equal(html.includes('aria-label="Account menu"'), signedIn);
      assert.equal(html.includes('href="/register"'), !signedIn);
      assert.equal(html.includes('href="/login"'), !signedIn);
      if (component === nav) assert.match(html, /<a(?=[^>]*href="\/sites")(?=[^>]*aria-current="page")/);
    }
  }
});

test('About displays staff edits in the article, section navigation and preview', async () => {
  const page = { id: 'a', slug: 'our-team', title: 'New guides', content: '\nFirst line\nSecond line', heroImage: '/brand/illustrations/fieldwork.svg' };
  routes['/about'] = [page];
  const article = await render('about/[slug]/', {}, page.slug);
  assert.match(article, /New guides[\s\S]*fieldwork.svg[\s\S]*First line[\s\S]*Second line/);
  const layout = require('../app/about/[slug]/layout.tsx').default;
  const nav = await markup(await layout({ children: 'Article' }), '/about/our-team');
  assert.match(nav, /aria-current="page"[^>]*>New guides/);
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
