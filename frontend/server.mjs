import { AsyncLocalStorage } from 'node:async_hooks';
import { createServer, ServerResponse } from 'node:http';
import next from 'next';

const port = Number(process.env.PORT || 3000);
const hostname = process.env.HOSTNAME || '127.0.0.1';
const app = next({ dev: false, hostname, port });
await app.prepare();
const handle = app.getRequestHandler();

// Next renders its error page with status 500 for unhandled API failures.
// Keep a throttle signal local to the request that actually failed.
const responses = new AsyncLocalStorage();
globalThis.markRateLimited = seconds => {
  const response = responses.getStore();
  if (response) response.retryAfter = seconds;
};

class PageResponse extends ServerResponse {
  writeHead(status, ...rest) {
    if (status === 500 && this.retryAfter) {
      this.setHeader('Retry-After', this.retryAfter);
      this.setHeader('Cache-Control', 'private, no-store');
      return super.writeHead(429, ...rest);
    }
    return super.writeHead(status, ...rest);
  }
}

const server = createServer({ ServerResponse: PageResponse }, (req, res) => {
  // The API counts wrong passwords per visitor. A browser cannot choose its own address.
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
