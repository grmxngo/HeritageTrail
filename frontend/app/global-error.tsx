'use client';
// Root-level error boundary rendered when the root layout itself fails.
import { useEffect } from 'react';

export default function GlobalError({
  error,
  reset,
}: {
  error: Error & { digest?: string };
  reset: () => void;
}) {
  useEffect(() => {
    if (error.digest) console.error('Global error digest:', error.digest);
  }, [error]);

  return (
    <html lang="en">
      <body style={{ fontFamily: 'Newsreader, Georgia, serif', background: '#f6f2e9', color: '#303b31', padding: '3rem 1.5rem' }}>
        <main style={{ maxWidth: '42rem', margin: '0 auto' }} role="alert">
          <p style={{ fontSize: '0.8125rem', letterSpacing: '0.16em', textTransform: 'uppercase', color: '#344c3c', fontFamily: 'Manrope, Segoe UI, sans-serif', fontWeight: 600 }}>
            Connection interrupted
          </p>
          <h1>We couldn’t load HeritageTrail.</h1>
          <p style={{ fontFamily: 'Manrope, Segoe UI, sans-serif', lineHeight: 1.65 }}>Please try again in a moment. Your account and saved data have not been changed.</p>
          <button
            type="button"
            onClick={reset}
            style={{ padding: '0.75rem 1.5rem', background: '#344c3c', color: '#ffffff', border: 0, borderRadius: '999px', fontFamily: 'Manrope, Segoe UI, sans-serif', fontWeight: 600, cursor: 'pointer' }}
          >
            Try again
          </button>
        </main>
      </body>
    </html>
  );
}
