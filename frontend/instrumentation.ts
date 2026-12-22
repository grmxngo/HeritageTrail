// The framework calls this only for an uncaught error. An optional gallery
// request handled by its component must never change the page's status.
export function onRequestError(error: unknown) {
  if (!(error instanceof Error) || !('digest' in error)) return;
  const limit = /^HT_LIMIT_([1-9][0-9]?)$/.exec(String(error.digest));
  if (!limit) return;
  const server = globalThis as typeof globalThis & { markRateLimited?: (seconds: number) => void };
  server.markRateLimited?.(Number(limit[1]));
}
