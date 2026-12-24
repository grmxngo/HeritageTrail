// Next.js configuration of the public website.
//   • rewrites: every /backend/… request of the browser is proxied to the ASP.NET Core backend, so the API and the
//     media live on the site's own origin (one origin: cookies work, no CORS in the browser).
//   • headers: security headers including CSP and HSTS (in production).
//   • The production HTTP entry point is server.mjs.

const origin = process.env.HT_API_ORIGIN || 'http://127.0.0.1:5382';
const assetOrigin = new URL(process.env.HT_S3_PUBLIC || 'http://127.0.0.1:9200/heritagetrail').origin;
const csp = [
  "default-src 'self'",
  // The development bundler evaluates modules during hot reload.
  process.env.NODE_ENV === 'development'
    ? "script-src 'self' 'unsafe-inline' 'unsafe-eval'"
    : "script-src 'self' 'unsafe-inline'",
  "style-src 'self' 'unsafe-inline'",
  `img-src 'self' data: https: ${assetOrigin}`,
  "media-src 'self' https:",
  "font-src 'self'",
  "connect-src 'self'",
  "object-src 'none'",
  "base-uri 'self'",
  "frame-ancestors 'none'",
  "form-action 'self'",
].join('; ');

const securityHeaders = [
  { key: 'Content-Security-Policy', value: csp },
  { key: 'X-Content-Type-Options', value: 'nosniff' },
  { key: 'X-Frame-Options', value: 'DENY' },
  { key: 'Referrer-Policy', value: 'strict-origin-when-cross-origin' },
  { key: 'Permissions-Policy', value: 'camera=(), microphone=(), geolocation=()' },
  ...(process.env.NODE_ENV === 'production'
    ? [{ key: 'Strict-Transport-Security', value: 'max-age=31536000; includeSubDomains' }]
    : []),
];

const config = {
  // A custom HTTP entry point needs the full Next request handler.
  poweredByHeader: false,
  // Send titles, descriptions and canonical URLs in the initial head on every route.
  htmlLimitedBots: /.*/,
  images: {
    // Intermediate sizes keep laptop covers and narrow columns close to their rendered width.
    deviceSizes: [480, 640, 750, 828, 960, 1080, 1200, 1440, 1600, 1920, 2560],
    imageSizes: [16, 32, 48, 64, 96, 128, 160, 256, 320, 384],
    formats: ['image/webp'],
  },
  // Photographs pass through here to the API, which refuses a request over 30 MB itself.
  experimental: { middlewareClientMaxBodySize: 30_000_000 },
  async headers() {
    return [
      { source: '/:path*', headers: securityHeaders },
      // The admin photo editor previews a local file before uploading it.
      { source: '/admin/:path*', headers: [{ key: 'Content-Security-Policy', value: csp.replace("img-src 'self'", "img-src 'self' blob:") }] },
    ];
  },
  async rewrites() {
    const consoleRoutes = ['/admin/:path*', '/coordinator/:path*', '/auth/logout', '/css/:path*', '/js/admin.js', '/images/:path*', '/error/:code'];
    return [
      { source: '/backend/:path*', destination: `${origin}/:path*` },
      ...consoleRoutes.map(source => ({ source, destination: origin + source })),
    ];
  },
};
export default config;
