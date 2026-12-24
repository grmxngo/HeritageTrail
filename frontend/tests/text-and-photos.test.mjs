// Descriptions for search results, and the addresses of the photographs of every guide.
import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { openingSentence, summariseText } from '../src/lib/seo.ts';
import { media, mediaThumb, imageProps } from '../src/lib/media.ts';
import { filmDetails } from '../src/features/sites/lib/films.ts';
import { programmes, sites } from './support/seed.mjs';

const texts = [...sites.map(site => [site.slug, site.historicalBackground]), ...programmes.map(item => [item.slug, item.description])];
for (const [slug, text] of texts) {
  const clean = text.replace(/\s+/g, ' ').trim();
  for (const length of [60, 158, 240]) {
    test(`${slug}: a ${length}-character summary ends on a whole word`, () => {
      const summary = summariseText(text, length);
      assert.ok(summary.length <= length);
      if (clean.length <= length) return assert.equal(summary, clean);
      const kept = summary.slice(0, -1);
      assert.equal(summary.at(-1), '…');
      assert.ok(clean.startsWith(kept));
      assert.equal(clean[kept.length], ' ');
    });
  }
  test(`${slug}: a card with a minimum length does not stop at a very short sentence`, () => {
    const opening = openingSentence(text, 60);
    assert.ok(opening.length >= openingSentence(text).length && opening.length <= 180);
    assert.ok(clean.startsWith(opening.replace(/…$/, '')));
    assert.match(opening, /[.!?…]$/);
  });
  test(`${slug}: the card opens with the start of the text`, () => {
    const opening = openingSentence(text);
    assert.ok(opening.length > 0 && opening.length <= 158);
    assert.ok(clean.startsWith(opening.replace(/…$/, '')));
  });
}
for (const path of [...sites.flatMap(site => site.images), ...programmes.flatMap(item => item.posterUrl ?? [])]) {
  test(`${path} has a same-origin original and preview`, () => {
    assert.equal(media(path), '/backend' + path);
    assert.equal(imageProps(path).unoptimized, false);
    assert.equal(mediaThumb(path), '/backend/images/thumbs/' + path.slice('/images/'.length).replace(/\.[^.]+$/, '.webp'));
  });
}
for (const { slug, explainerVideo } of sites.filter(site => site.explainerVideo)) {
  test(`${slug}: the film has a title and a caption file with timed text`, () => {
    const film = filmDetails(explainerVideo);
    assert.ok(film?.title && film.track);
    const file = new URL('../public' + film.track, import.meta.url);
    assert.ok(existsSync(file), film.track);
    const captions = readFileSync(file, 'utf8');
    assert.match(captions, /^\uFEFF?WEBVTT/);
    assert.match(captions, /\d\d:\d\d\.\d{3} --> /);
  });
}
