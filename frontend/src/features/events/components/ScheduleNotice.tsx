'use client';

import { useEffect, useState } from 'react';
import { useRouter } from 'next/navigation';

// The server groups the schedule. Refresh the existing route without replacing
// the visitor's filter, scroll position or search input.
export default function ScheduleNotice({ notice, nextChange }: { notice: string; nextChange: number | null }) {
  const router = useRouter();
  const [offline, setOffline] = useState(false);

  useEffect(() => {
    const minute = 60_000;
    let timer: ReturnType<typeof setTimeout>;

    // Loads the schedule again, but not in a hidden tab or without a connection.
    function refresh() {
      clearTimeout(timer);
      setOffline(!navigator.onLine);
      if (document.hidden || !navigator.onLine) return;
      router.refresh();
      schedule();
    }

    // Waits for the next start or end, and never longer than a minute.
    function schedule() {
      const remaining = nextChange === null ? minute : nextChange - Date.now();
      timer = setTimeout(refresh, remaining > 0 ? Math.min(remaining, minute) : minute);
    }

    // A slow first load can cross the boundary before the page is interactive.
    if (!navigator.onLine || (nextChange !== null && nextChange <= Date.now())) refresh();
    else schedule();
    document.addEventListener('visibilitychange', refresh);
    window.addEventListener('online', refresh);
    window.addEventListener('offline', refresh);
    return () => {
      clearTimeout(timer);
      document.removeEventListener('visibilitychange', refresh);
      window.removeEventListener('online', refresh);
      window.removeEventListener('offline', refresh);
    };
  }, [router, nextChange]);

  const message = offline ? 'You’re offline. The schedule may be out of date.' : notice;
  return message ? <p role="status">{message}</p> : null;
}
