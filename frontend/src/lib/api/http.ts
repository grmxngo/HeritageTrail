// A small fetch wrapper with the behaviour every API call needs: cookies for the signed-in member, a timeout,
// JSON in and out, and one error type for every failure so pages can react without knowing about HTTP.

/** An API call that did not succeed. `status` is the HTTP status, or 0 when the server could not be reached. */
export class ApiError extends Error {
  readonly digest?: string;
  constructor(
    public readonly status: number,
    message: string,
    public readonly delivery?: string,
    retryAfter?: string | null,
  ) {
    super(message);
    this.name = 'ApiError';
    // Next exposes an error digest to the error boundary. Only expose a delay.
    if (status === 429) {
      const seconds = Number(retryAfter);
      this.digest = 'HT_LIMIT_' + (Number.isInteger(seconds) && seconds > 0 && seconds <= 60 ? seconds : 60);
    }
  }
}

/** True for the error that means "nobody is signed in" (HTTP 401): the page should send the visitor to log in. */
export const isUnauthorized = (error: unknown): error is ApiError =>
  error instanceof ApiError && error.status === 401;

/**
 * Builds the request function. `fetcher` is a parameter so the unit tests can pass a fake one.
 */
export function createApiClient(base: string, fetcher: typeof fetch = fetch) {
  return async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
    let response: Response;

    // 1. Send. "credentials: include" sends and receives the sign-in cookie; "no-store" never answers from a
    //    cache, because the data can change in the admin console at any moment. A request that takes longer
    //    than 15 seconds is aborted.
    try {
      response = await fetcher(`${base.replace(/\/$/, '')}${path}`, {
        cache: 'no-store',
        credentials: 'include',
        ...init,
        signal: init.signal ?? AbortSignal.timeout(15000),
        headers: { Accept: 'application/json', ...init.headers },
      });
    } catch (error) {
      // A caller that cancelled its own request gets its own error back unchanged.
      if (init.signal?.aborted) throw error;
      throw new ApiError(0, 'Cannot reach the server. Please try again.');
    }

    // 2. Read the body as JSON (a 204 has none).
    const data: unknown = response.status === 204 ? undefined : await response.json().catch(() => undefined);

    // 3. A failed status becomes an ApiError carrying the message the API wrote, if there is one.
    if (!response.ok) {
      const detail = data as { error?: unknown; title?: unknown; delivery?: unknown } | undefined;
      const message = typeof detail?.error === 'string'
        ? detail.error
        : typeof detail?.title === 'string'
          ? detail.title
          : response.status >= 500 ? 'Cannot reach the server. Please try again.' : `Request failed (${response.status}).`;
      throw new ApiError(response.status, message, typeof detail?.delivery === 'string' ? detail.delivery : undefined,
        response.headers.get('Retry-After'));
    }

    // 4. A successful status with a body that is not JSON means something is wrong with the server.
    if (response.status !== 204 && data === undefined) {
      throw new ApiError(502, 'The server returned an invalid response.');
    }

    return data as T;
  };
}
