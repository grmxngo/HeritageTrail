'use client';
// The error page of a route: shown when the page's data could not be loaded (for example the backend is down).
// It is a client component because "Try again" calls reset(), which re-renders the route.
import { useEffect } from 'react';

export default function ErrorPage({ error, reset }: { error: Error & { digest?: string }; reset: () => void }) {
  useEffect(() => {
    if (error.digest) console.error('Route error digest:', error.digest);
  }, [error]);

  return (
    <section className="error-state" role="alert">
      <p className="eyebrow">Connection interrupted</p>
      <h1>We couldn’t load this page.</h1>
      <p>Please try again. Your account and saved data have not been changed.</p>
      <button className="btn" onClick={reset}>Try again</button>
    </section>
  );
}
