// How the web server answers when the API behind a page limits requests or is down. server.mjs uses it for every response.
import { AsyncLocalStorage } from 'node:async_hooks';
import { readFileSync } from 'node:fs';
import { ServerResponse } from 'node:http';

// Next renders its error page with status 500 for unhandled API failures.
// Keep a throttle signal local to the request that actually failed.
export const responses = new AsyncLocalStorage();
globalThis.markRateLimited = seconds => {
  const response = responses.getStore();
  if (response) response.retryAfter = seconds;
};

const unavailable = readFileSync(new URL('./public/unavailable.html', import.meta.url));

export class PageResponse extends ServerResponse {
  writeHead(status, ...rest) {
    if (status === 500 && this.retryAfter) {
      this.setHeader('Retry-After', this.retryAfter);
      this.setHeader('Cache-Control', 'private, no-store');
      return super.writeHead(429, ...rest);
    }
    // An answer 500 without a type is Next's bare "Internal Server Error": the API behind a staff page is down.
    if (status === 500 && !this.hasHeader('Content-Type') && this.req.headers.accept?.includes('text/html')) {
      this.explained = unavailable;
      this.setHeader('Content-Type', 'text/html; charset=utf-8');
      this.setHeader('Cache-Control', 'no-store');
      this.removeHeader('Content-Length');
      return super.writeHead(503);
    }
    return super.writeHead(status, ...rest);
  }

  end(body, ...rest) {
    // Decide before Node measures the short body.
    if (!this.headersSent && this.statusCode === 500) this.writeHead(500);
    return this.explained ? super.end(this.explained) : super.end(body, ...rest);
  }
}
