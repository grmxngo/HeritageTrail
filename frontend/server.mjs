import { createServer } from 'node:http';
import next from 'next';
import { PageResponse, responses } from './page-response.mjs';

const port = Number(process.env.PORT || 3000);
const hostname = process.env.HOSTNAME || '127.0.0.1';
const app = next({ dev: false, hostname, port });
await app.prepare();
const handle = app.getRequestHandler();

// This computer answers to several names, but logins and the API's origin check belong to the public address.
// A page opened under another local name moves there, so its forms work.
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
