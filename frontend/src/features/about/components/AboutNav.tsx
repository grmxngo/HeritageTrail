'use client';
import Link from 'next/link';
import { usePathname } from 'next/navigation';
import type { AboutPage } from '@/lib/api/contracts';

// Links to the About pages. The current page is marked for screen readers and styling.
export default function AboutNav({
  pages,
  itemClassName,
  linkClassName,
}: {
  pages: AboutPage[];
  itemClassName: string;
  linkClassName: string;
}) {
  const pathname = usePathname();
  return (
    <>
      {pages.map((p) => {
        const href = `/about/${p.slug}`;
        const active = pathname === href;
        return (
          <li key={p.id} className={itemClassName}>
            <Link href={href} className={linkClassName} aria-current={active ? 'page' : undefined}>
              {p.title}
            </Link>
          </li>
        );
      })}
    </>
  );
}
