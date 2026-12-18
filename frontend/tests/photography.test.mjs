import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { artDirection } from '../src/features/sites/lib/direction.ts';
import directions from '../src/features/sites/story-art.json' with { type: 'json' };
import { media, mediaThumb } from '../src/lib/media.ts';
import { filmDetails } from '../src/features/sites/lib/films.ts';

const read = path => JSON.parse(readFileSync(new URL(path, import.meta.url), 'utf8'));
const sites = read('../../backend/src/HeritageTrail.Web/Content/Seed/sites.json');
const images = new Map(sites.map(site => [site.Slug, site.Images]));

test('each curated story uses its own seal and accounts for every seed photograph', () => {
  assert.deepEqual(Object.keys(directions).sort(), [...images.keys()].sort());
  const seals = new Set();
  for (const [slug, art] of Object.entries(directions)) {
    assert.ok(art.mark && !seals.has(art.mark), slug);
    seals.add(art.mark);
    assert.equal(art.titles.length, 3, slug);
    assert.ok(art.titles.every(title => title.trim()), slug);
    const paths = art.photos.map(({ index: number, alt: caption }) => {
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

test('public previews follow the shared thumbnail rules', () => {
  for (const [path, expected] of Object.entries(read('../../shared/contracts/thumbnails.json'))) {
    assert.equal(mediaThumb(path), media(expected));
  }
});

test('the media register covers the original photos, previews and films', () => {
  const paths = new Set();
  const urls = new Set();
  for (const [path, credit] of Object.entries(read('../../shared/media-credits.json'))) {
    assert.ok(credit.author && credit.license && credit.source && !urls.has(credit.source), path);
    urls.add(credit.source);
    for (const [file, hash] of Object.entries({ [path]: credit.sha256, ...credit.derivatives })) {
      assert.ok(!paths.has(media(file)), file);
      assert.match(hash, /^[0-9a-f]{64}$/);
      paths.add(media(file));
    }
  }
  for (const site of sites) {
    for (const path of site.Images) {
      assert.ok(paths.has(media(path)), path);
      assert.ok(paths.has(mediaThumb(path)), path);
    }
  }
  const films = sites.map(site => site.ExplainerVideo).filter(Boolean).map(media);
  assert.deepEqual(films.sort(), [...paths].filter(path => path.endsWith('.webm')).sort());
});

test('film details include their credits and caption files', () => {
  const films = read('../src/features/sites/site-films.json');
  const credits = read('../../shared/media-credits.json');
  assert.deepEqual(Object.keys(films).sort(), sites.map(site => site.ExplainerVideo).filter(Boolean).sort());
  for (const path of Object.keys(films)) {
    const film = filmDetails(path);
    const poster = path.replace(/\.webm$/, '.webp');
    assert.ok(Object.hasOwn(credits[path].derivatives, poster), poster);
    assert.ok(film.title && film.licenseUrl && film.author && film.source);
    assert.match(readFileSync(new URL('../public' + film.track, import.meta.url), 'utf8'), /^WEBVTT/);
  }
  assert.equal(filmDetails('/uploads/custom.webm'), undefined);
});

for (const [slug, originals] of images) {
  test(slug + ' preserves photo order and drops removed cover metadata', () => {
    const ordered = directions[slug].photos.map(({ index }) => '/images/sites/' + slug + '/img' + index + '.jpg');
    const initial = artDirection({ slug, images: originals });
    assert.deepEqual([initial.cover, ...initial.rest], ordered);
    const replacement = 'https://media.example.test/new.webp';
    const updated = artDirection({ slug, images: [replacement, ...ordered.slice(1)] });
    assert.equal(updated.original, false);
    assert.ok([replacement, ...ordered.slice(1)].includes(updated.cover));
    assert.deepEqual(new Set([updated.cover, ...updated.rest]), new Set([replacement, ...ordered.slice(1)]));
    assert.equal(updated.captions.has(replacement), false);
    const empty = artDirection({ slug, images: [] });
    assert.equal(empty.cover, undefined);
    assert.deepEqual(empty.rest, []);
  });
}
