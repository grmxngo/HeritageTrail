// Runtime API, media and map configuration shared across server and browser modules.
// Keep secrets out of this file; public client requests stay same-origin via the /backend proxy.

// Where the API lives. On the server (rendering a page) the request goes straight to the backend origin; in
// the browser it goes to "/backend/…", a path the Next.js server proxies to the same origin. Using a relative
// address in the browser keeps the API on the site's own origin, so cookies and CORS stay simple.
const API_ORIGIN = process.env.HT_API_ORIGIN || 'http://127.0.0.1:5182';
export const API_BASE = typeof window === 'undefined' ? API_ORIGIN : '/backend';

// Media (photographs, films, uploads) are served by the backend too; in the browser they go through the
// same "/backend" proxy.
export const MEDIA_BASE = '/backend';

// "View on map" opens OpenStreetMap centred on the site's coordinates (zoom 15 shows the monument itself).
export const locationMapUrl = (latitude: number, longitude: number) =>
  `https://www.openstreetmap.org/?mlat=${latitude}&mlon=${longitude}#map=15/${latitude}/${longitude}`;
