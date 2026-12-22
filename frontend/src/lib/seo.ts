// Shared metadata and structured-data helpers.

export const PUBLIC_SITE_URL = (process.env.HT_PUBLIC_URL || 'http://127.0.0.1:3200').replace(/\/$/, '');

/** Collapses whitespace and trims text cleanly at a word boundary for meta descriptions. */
export function summariseText(text: string, maxLength = 158): string {
  const clean = text.replace(/\s+/g, ' ').trim();
  if (clean.length <= maxLength) return clean;
  const cut = clean.slice(0, maxLength - 1);
  const lastSpace = cut.lastIndexOf(' ');
  return (lastSpace > maxLength * 0.6 ? cut.slice(0, lastSpace) : cut).trimEnd() + '…';
}

/** The first sentence of a text, for cards, so that they do not stop in the middle of the second one. */
export function openingSentence(text: string): string {
  return summariseText(/^.*?[.!?](?=\s|$)/.exec(text.trim())?.[0] ?? text);
}
