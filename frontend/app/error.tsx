'use client';
// The error page of a route: shown when the page's data could not be loaded (for example the backend is down).
// "Try again" asks the server for the page again. The reset() of Next would only draw the same failed answer.
import { useEffect } from 'react';

const retry = () => window.location.reload();

export default function ErrorPage({ error }: { error: Error & { digest?: string } }) {
  useEffect(() => {
    if (error.digest) console.error('Route error digest:', error.digest);
  }, [error]);

  const limit = /^HT_LIMIT_([1-9][0-9]?)$/.exec(error.digest ?? '');
  if (limit) return (
    <section className="error-state" role="alert">
      <h1>Too many requests</h1>
      <p>Please wait {limit[1]} seconds before trying again.</p>
      <button className="btn" onClick={retry}>Try again</button>
    </section>
  );

  return (
    <section className="error-state" role="alert">
      <p className="eyebrow">Connection interrupted</p>
      <h1>We couldn’t load this page</h1>
      <p>Please try again. Your account and saved data have not been changed.</p>
      <button className="btn" onClick={retry}>Try again</button>
    </section>
  );
}
