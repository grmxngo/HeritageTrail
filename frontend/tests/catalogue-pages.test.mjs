// Renders every guide and every programme of the shipped catalogue and compares the page with the record.
import test, { after, mock } from 'node:test';
import assert from 'node:assert/strict';
import { eventClock, programmeTime } from '../src/features/events/lib/event-time.ts';
import { itineraryStep } from '../src/features/events/lib/itinerary.ts';
import { decode, renderPage, route, structuredData, visibleText } from './support/render.mjs';
import { programmes, sites } from './support/seed.mjs';
import { sitePhotos } from '../src/features/sites/lib/site-photos.ts';

test('a step of a programme of several days names its day', () => {
  assert.deepEqual(itineraryStep('2027-03-10 07:30 — Meet at the gate.'), { time: '10 Mar, 07:30', text: 'Meet at the gate.' });
  assert.deepEqual(itineraryStep('07:30 - Meet at the gate.'), { time: '07:30', text: 'Meet at the gate.' });
  assert.deepEqual(itineraryStep('Bring water.'), { text: 'Bring water.' });
});

const tidy = text => text.replace(/\s+/g, ' ').trim();
const transport = mock.method(globalThis, 'fetch', async url => {
  const [, , , kind, slug] = new URL(url).pathname.split('/');
  if (kind === 'gallery' || kind === 'stories') return Response.json([]);
  if (kind === 'sites') {
    const site = sites.find(item => item.slug === slug);
    return Response.json({
      site,
      events: programmes.filter(item => item.siteId === site.id),
      related: sites.filter(item => item !== site && item.category === site.category && !item.isAssociated).slice(0, 3),
    });
  }
  const programme = programmes.find(item => item.slug === slug);
  return Response.json({ ...programme, site: sites.find(item => item.id === programme.siteId) });
});
after(() => transport.mock.restore());

for (const site of sites) {
  test(`guide ${site.slug}`, async t => {
    const html = await renderPage('sites/[slug]/', { slug: site.slug });
    const text = visibleText(html);

    await t.test('has one main heading, the name of the place', () => {
      const headings = [...html.matchAll(/<h1[^>]*>([\s\S]*?)<\/h1>/g)];
      assert.equal(headings.length, 1);
      assert.equal(tidy(visibleText(headings[0][1])), site.name);
    });
    await t.test('prints the full history, architecture and culture texts', () => {
      for (const field of ['historicalBackground', 'architectureSignificance', 'culturalBackground']) {
        for (const paragraph of site[field].split(/\n+/).map(tidy).filter(Boolean)) {
          assert.ok(text.includes(paragraph), field + ': ' + paragraph.slice(0, 80));
        }
      }
    });
    await t.test('lists every fact once', () => {
      const items = [...html.matchAll(/<li[^>]*>([\s\S]*?)<\/li>/g)].map(match => tidy(visibleText(match[1])));
      for (const fact of site.facts) assert.equal(items.filter(item => item === tidy(fact)).length, 1, fact);
    });
    await t.test('shows the whole timeline in order', () => {
      let from = 0;
      for (const point of site.timeline) {
        const at = text.indexOf(tidy(point.text), from);
        assert.ok(at >= 0, point.year + ' ' + point.text);
        from = at;
      }
    });
    await t.test('opens the map at the stored coordinates', () => {
      assert.ok(decode(html).includes(`mlat=${site.lat}&mlon=${site.lon}#map=15/${site.lat}/${site.lon}`));
    });
    await t.test('describes the same place to search engines', async () => {
      const [place, trail] = structuredData(html);
      assert.equal(place.name, site.name);
      assert.deepEqual(place.geo, { '@type': 'GeoCoordinates', latitude: site.lat, longitude: site.lon });
      assert.equal(trail.itemListElement.at(-1).name, site.name);
      const metadata = await route('sites/[slug]/').generateMetadata({ params: Promise.resolve({ slug: site.slug }) });
      assert.equal(metadata.title, site.name);
      assert.equal(metadata.alternates.canonical, '/sites/' + site.slug);
      assert.ok(metadata.description.length > 40 && metadata.description.length <= 158);
    });
    await t.test('describes each content photograph and gives the cover priority', () => {
      const images = [...html.matchAll(/<img[^>]*>/g)].map(match => match[0]);
      assert.ok(images.length > 0);
      for (const image of images) assert.match(image, / alt="/);
      assert.match(images[0], /fetchPriority="high"/i);
    });
    await t.test('links its programmes and related guides, never itself', () => {
      for (const programme of programmes.filter(item => item.siteId === site.id)) {
        assert.ok(html.includes(`href="/events/${programme.slug}"`), programme.slug);
      }
      assert.ok(!html.includes(`href="/sites/${site.slug}"`));
    });
    await t.test('puts the cover first and repeats no photograph', () => {
      const photos = sitePhotos(site).map(photo => photo.src);
      assert.equal(photos[0], site.coverImage);
      assert.deepEqual([...photos].sort(), [...new Set(site.images)].sort());
    });
  });
}

for (const programme of programmes) {
  const site = sites.find(item => item.id === programme.siteId);
  test(`programme ${programme.slug}`, async t => {
    const html = await renderPage('events/[slug]/', { slug: programme.slug });
    const text = visibleText(html);

    await t.test('has one main heading, the title', () => {
      const headings = [...html.matchAll(/<h1[^>]*>([\s\S]*?)<\/h1>/g)];
      assert.equal(headings.length, 1);
      assert.equal(tidy(visibleText(headings[0][1])), programme.title);
    });
    await t.test('prints the description, the hours and the offset of the venue', () => {
      assert.ok(text.includes(tidy(programme.description)));
      const { startDate, endDate, timeZone } = programme;
      const start = eventClock(startDate, timeZone);
      assert.ok(text.includes(`${start.time} to ${programmeTime(endDate, startDate, timeZone)} (${start.offset})`));
    });
    await t.test('lists each itinerary step in order', () => {
      let from = 0;
      for (const step of programme.itinerary) {
        // The time is the heading of a step and the text stands under it.
        const { time, text: words } = itineraryStep(step);
        assert.ok(time, step);
        for (const part of [time, tidy(words)]) {
          const at = text.indexOf(part, from);
          assert.ok(at >= 0, step);
          from = at;
        }
      }
    });
    await t.test('links the guide of its place', () => {
      assert.ok(html.includes(`href="/sites/${site.slug}"`));
      assert.ok(text.includes(site.name));
    });
    await t.test('gives search engines the same times and address', () => {
      const [event] = structuredData(html);
      assert.equal(event.name, programme.title);
      assert.equal(event.startDate, programme.startDate);
      assert.equal(event.endDate, programme.endDate);
      assert.equal(event.location.address, site.location);
    });
  });
}
