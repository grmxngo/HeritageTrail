import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { sitePhotos } from '../src/features/sites/lib/site-photos.ts';
import { routePhotos } from '../src/features/events/lib/route-photos.ts';
import catalogue from '../src/features/sites/catalogue-photos.json' with { type: 'json' };
import { imageProps, media, mediaThumb, thumbnailProps } from '../src/lib/media.ts';
import { filmDetails } from '../src/features/sites/lib/films.ts';

const read = path => JSON.parse(readFileSync(new URL(path, import.meta.url), 'utf8'));
const sites = read('../../backend/src/HeritageTrail.Web/Content/Seed/sites.json');
const images = new Map(sites.map(site => [site.Slug, site.Images]));

test('the Angkor walk uses four different site views and never brings a removed image back', () => {
  const site = { slug: 'angkor-wat', images: images.get('angkor-wat') };
  const event = { slug: 'temple-walk-angkor', site };
  const photos = routePhotos(event);
  assert.equal(new Set(photos.map(photo => photo.src)).size, 4);
  assert.match(photos[0].alt, /causeway/);
  assert.match(photos[1].alt, /gallery/);
  site.images = site.images.filter(src => src !== photos[0].src);
  assert.ok(routePhotos(event).every(photo => site.images.includes(photo.src)));
  assert.deepEqual(routePhotos({ slug: 'event-without-site' }), []);
});

test('the catalogue describes every seed photo exactly once', () => {
  assert.deepEqual(Object.keys(catalogue).sort(), [...images.keys()].sort());
  for (const [slug, entries] of Object.entries(catalogue)) {
    const paths = entries.map(({ index, alt }) => {
      assert.ok(alt.trim(), slug);
      return '/images/sites/' + slug + '/img' + index + '.jpg';
    });
    assert.deepEqual(paths.sort(), [...images.get(slug)].sort(), slug);
  }
});

test('the homepage and stored covers reference published photographs', () => {
  const home = read('../src/features/home/home-art.json');
  for (const site of sites) assert.ok(site.Images.includes(site.CoverImage), site.Slug);
  assert.ok(images.get(home.siteSlug).includes(home.hero.source));
  for (const crop of [home.hero.desktop, home.hero.mobile]) {
    assert.ok(readFileSync(new URL('../public' + crop, import.meta.url)).length > 0);
  }
  const slugs = [home.siteSlug, ...home.featured];
  assert.equal(new Set(slugs).size, slugs.length);
  for (const slug of slugs) assert.ok(images.has(slug), slug);
});

test('uploads keep the same image and preview after a move, including legacy URLs', () => {
  const key = 'b'.repeat(32) + '.webp';
  for (const props of [imageProps, thumbnailProps]) {
    const path = '/images/uploads/' + key;
    assert.deepEqual(props(path), { src: '/backend' + path, unoptimized: true });
    const legacy = 'https://storage.example.test/images/' + key;
    assert.deepEqual(props(legacy), { src: legacy, unoptimized: true });
  }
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

test('films have titles, caption files and a recorded source', () => {
  const films = read('../src/features/sites/site-films.json');
  const credits = read('../../shared/media-credits.json');
  assert.deepEqual(Object.keys(films).sort(), sites.map(site => site.ExplainerVideo).filter(Boolean).sort());
  for (const path of Object.keys(films)) {
    const film = filmDetails(path);
    const poster = path.replace(/\.webm$/, '.webp');
    assert.ok(Object.hasOwn(credits[path].derivatives, poster), poster);
    assert.ok(film.title && credits[path].licenseUrl && credits[path].author && credits[path].source);
    assert.match(readFileSync(new URL('../public' + film.track, import.meta.url), 'utf8'), /^WEBVTT/);
  }
  assert.equal(filmDetails('/uploads/custom.webm'), undefined);
});

// Exercise every cover choice. Changing the cover must not transfer its caption or crop.
for (const [slug, originals] of images) {
  test(slug + ' preserves reading order and photo metadata after cover changes and removals', () => {
    const order = catalogue[slug].map(({ index }) => '/images/sites/' + slug + '/img' + index + '.jpg');
    const cover = sites.find(site => site.Slug === slug).CoverImage;
    assert.equal(order[0], cover);
    for (const coverImage of originals) {
      const edited = sitePhotos({ slug, images: originals, coverImage });
      assert.deepEqual(edited.map(p => p.src), [coverImage, ...order.filter(src => src !== coverImage)]);
      for (const photo of edited) {
        const meta = catalogue[slug][order.indexOf(photo.src)];
        assert.equal(photo.alt, meta.alt);
        assert.equal(photo.focus, meta.focus);
        assert.equal(photo.mobile, meta.mobile);
        assert.equal(photo.contain, meta.contain);
      }
    }

    const replacement = 'https://media.example.test/new.webp';
    const retained = [replacement, ...order.slice(1)];
    const updated = sitePhotos({ slug, images: retained, coverImage: cover });
    assert.deepEqual(updated.map(p => p.src), retained);
    assert.deepEqual(updated[0], { src: replacement });
    assert.deepEqual(sitePhotos({ slug, images: [], coverImage: cover }), []);
  });
}

test('staff metadata follows the file even when the guide has no catalogue entry', () => {
  const photoNotes = [
    { url: 'removed.webp', description: 'Old view', focusX: 0, focusY: 0 },
    { url: 'new.webp', description: 'Stone gateway', focusX: 100, focusY: 35 },
  ];
  const site = { slug: 'new-guide', images: ['other.webp', 'new.webp'], photoNotes };
  const expected = { src: 'new.webp', alt: 'Stone gateway', focus: '100% 35%' };
  assert.deepEqual(sitePhotos(site), [{ src: 'other.webp' }, expected]);
  assert.deepEqual(sitePhotos({ ...site, coverImage: 'new.webp' }), [expected, { src: 'other.webp' }]);
});
