import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { loadTsModule } from './helpers/load-ts.mjs';

const read = path => JSON.parse(readFileSync(new URL(path, import.meta.url), 'utf8'));
const sites = read('../../backend/src/HeritageTrail.Web/Content/Seed/sites.json');
const images = new Map(sites.map(site => [site.Slug, site.Images]));
const { directions } = await loadTsModule('../src/features/sites/story-art.ts');

test('each curated story uses its own seal and accounts for every seed photograph', () => {
  assert.deepEqual(Object.keys(directions).sort(), [...images.keys()].sort());
  const seals = new Set();
  for (const [slug, art] of Object.entries(directions)) {
    assert.ok(art.mark && !seals.has(art.mark), slug);
    seals.add(art.mark);
    const paths = art.photos.map(([number, caption]) => {
      assert.ok(caption.trim(), slug);
      return '/images/sites/' + slug + '/img' + number + '.jpg';
    });
    assert.deepEqual(paths.sort(), [...images.get(slug)].sort(), slug);
  }
});

test('card overrides, featured views and the collection reference existing sites and photographs', () => {
  const { covers } = read('../src/features/sites/photography.json');
  const home = read('../src/features/home/home-art.json');
  for (const [slug, cover] of Object.entries(covers)) assert.ok(images.get(slug)?.includes(cover), slug);
  assert.ok(home.views.some(view => view.image === home.hero.source));
  for (const { image } of home.views) assert.ok(images.get(home.siteSlug).includes(image), image);
  for (const { slug, image } of home.places) assert.ok(images.get(slug)?.includes(image), slug);
  const slugs = [home.siteSlug, ...home.places.map(item => item.slug), ...home.collection];
  assert.equal(new Set(slugs).size, slugs.length);
  for (const slug of slugs) assert.ok(images.has(slug), slug);
});
