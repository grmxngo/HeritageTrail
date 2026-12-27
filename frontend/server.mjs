import { createServer, ServerResponse } from 'node:http';
import { AsyncLocalStorage } from 'node:async_hooks';
import { readFileSync } from 'node:fs';
import next from 'next';

const port = Number(process.env.PORT || 3000);
const hostname = process.env.HOSTNAME || '127.0.0.1';
const app = next({ dev: false, hostname, port });
await app.prepare();
const handle = app.getRequestHandler();

// Next reports failed page renders as 500. instrumentation.ts signals throttling
// only for the current request, so a failed optional fetch cannot change another page.
const responses = new AsyncLocalStorage();
globalThis.markRateLimited = seconds => {
  const response = responses.getStore();
  if (response) response.retryAfter = seconds;
};
const unavailable = readFileSync(new URL('./public/unavailable.html', import.meta.url));

class PageResponse extends ServerResponse {
  writeHead(status, ...args) {
    if (status === 500 && this.retryAfter) {
      this.setHeader('Retry-After', this.retryAfter);
      this.setHeader('Cache-Control', 'private, no-store');
      status = 429;
    } else if (status === 500 && !this.hasHeader('Content-Type') &&
               this.req.headers.accept?.includes('text/html')) {
      // Next's proxy can write the status before calling end().
      this.showUnavailable = true;
      this.setHeader('Content-Type', 'text/html; charset=utf-8');
      this.setHeader('Cache-Control', 'no-store');
      this.removeHeader('Content-Length');
      return super.writeHead(503);
    }
    return super.writeHead(status, ...args);
  }

  end(body, ...args) {
    if (!this.headersSent && this.statusCode === 500) this.writeHead(500);
    return super.end(this.showUnavailable ? unavailable : body, ...args);
  }
}

// Use one origin for login cookies, forms and invitation links.
const publicSite = new URL(process.env.HT_PUBLIC_URL || 'http://127.0.0.1:3200');
const localNames = ['localhost', '127.0.0.1', '[::1]'];
const otherLocalHosts = localNames.includes(publicSite.hostname)
  ? localNames.filter(name => name !== publicSite.hostname).map(name => name + (publicSite.port && ':' + publicSite.port))
  : [];

const server = createServer({ ServerResponse: PageResponse }, (req, res) => {
  if (otherLocalHosts.includes(req.headers.host?.toLowerCase()) && ['GET', 'HEAD'].includes(req.method)
    && !req.url.startsWith('/backend/')) {
    res.writeHead(307, { Location: publicSite.origin + req.url, 'Cache-Control': 'no-store' });
    return res.end();
  }
  // Ignore forwarding headers supplied by the browser.
  req.headers['x-forwarded-for'] = req.socket.remoteAddress;
  return responses.run(res, () => handle(req, res));
}).listen(port, hostname);

// This custom entry point owns the HTTP listener. Drain requests before closing Next.
function shutdown() {
  if (!server.listening) return;
  server.close(async error => {
    if (error) throw error;
    await app.close();
  });
}

process.on('SIGTERM', shutdown);
process.on('SIGINT', shutdown);
