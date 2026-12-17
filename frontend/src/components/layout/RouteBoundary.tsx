'use client';

import { Suspense } from 'react';
import { usePathname } from 'next/navigation';
import RouteLoading from './RouteLoading';

export default function RouteBoundary({ children }: { children: React.ReactNode }) {
  const pathname = usePathname();
  return (
    <Suspense key={pathname} fallback={<RouteLoading />}>
      <div className="route-content">{children}</div>
    </Suspense>
  );
}
