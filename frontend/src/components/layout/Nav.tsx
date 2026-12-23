'use client';
// Primary public site header with responsive navigation drawer.
import Link from 'next/link';
import { usePathname } from 'next/navigation';
import { useEffect, useRef, useState } from 'react';
import Icon from '@/components/brand/Icon';
import MotionMark from '@/components/brand/MotionMark';
import BrandMark from '@/components/brand/BrandMark';
import type { CurrentUser } from '@/lib/api';
import AccountMenu from '@/features/account/components/AccountMenu';
import { workspace } from '@/features/auth/lib/auth-return';

const menus = [
  ['/', 'Home'],
  ['/sites', 'Heritage Sites'],
  ['/explore', 'Explore'],
  ['/about', 'About us'],
  ['/events', 'Events'],
  ['/gallery', 'Gallery'],
] as const;

export default function Nav({ user }: { user: CurrentUser | null }) {
  const role = user?.role;
  const signedIn = !!role;
  const portal = role ? workspace(role) : { href: '/register', label: 'REGISTER' };
  const pathname = usePathname();
  const [open, setOpen] = useState(false);
  const toggle = useRef<HTMLButtonElement>(null);
  const links = useRef<HTMLElement>(null);
  const close = () => setOpen(false);

  useEffect(() => {
    if (!open) return;
    const button = toggle.current;
    if (!button || !button.getClientRects().length) return close();
    // The drawer breakpoint also responds to the visitor's text size.
    const observer = new ResizeObserver(() => {
      if (!button.getClientRects().length) close();
    });
    observer.observe(button);
    links.current?.querySelector('a')?.focus({ preventScroll: true });
    const dismiss = (event: PointerEvent) => {
      if (event.target instanceof Node && !links.current?.contains(event.target) &&
          !toggle.current?.contains(event.target)) close();
    };
    document.addEventListener('pointerdown', dismiss);
    return () => {
      observer.disconnect();
      document.removeEventListener('pointerdown', dismiss);
    };
  }, [open]);

  useEffect(close, [pathname]);

  // The entry whose route starts with the current path is the open one. "Home" only matches the exact root,
  // otherwise every page would mark Home as open.
  const current = menus.find(([href]) => (href === '/' ? pathname === '/' : pathname.startsWith(href)))?.[0] ?? '';

  return (
    <header
      className="site-head"
      onBlur={event => {
        if (event.relatedTarget && !event.currentTarget.contains(event.relatedTarget)) close();
      }}
      onKeyDown={event => {
        if (open && event.key === 'Escape') {
          close();
          toggle.current?.focus();
        }
      }}
    >
      <div className="head-in">
        <Link prefetch={false} href="/" className="wordmark" aria-label="HeritageTrail home" onClick={close}>
          {pathname === '/' ? <MotionMark className="home-mark" /> : <BrandMark />} HeritageTrail
        </Link>

        <nav ref={links} id="primary-navigation" className={open ? 'nav nav-open' : 'nav'} aria-label="Main navigation">
          {menus.map(([href, label]) => (
            <Link prefetch={false}
              key={href}
              href={href}
              onClick={close}
              aria-current={href === current ? 'page' : undefined}
            >
              {label}
            </Link>
          ))}
          <a
            href={portal.href}
            className={signedIn ? "nav-portal" : "nav-register"}
            onClick={close}
            aria-current={pathname === portal.href ? 'page' : undefined}
          >
            {portal.label}
          </a>
          {!signedIn && (
            <Link prefetch={false} href="/login" className="nav-mobile-only" onClick={close}
              aria-current={pathname === '/login' ? 'page' : undefined}>Log in</Link>
          )}
        </nav>

        <div className={user ? 'nav-actions member-actions' : 'nav-actions'}>
          {user && <AccountMenu user={user} onOpen={close} />}
          {!signedIn && (
            <Link prefetch={false} href="/login" aria-current={pathname === '/login' ? 'page' : undefined} onClick={close}>Log in</Link>
          )}
          <button
            className="nav-toggle btn btn-ghost"
            aria-controls="primary-navigation"
            aria-expanded={open}
            ref={toggle}
            type="button"
            aria-label={open ? 'Close menu' : 'Menu'}
            onClick={() => setOpen(!open)}
          >
            <Icon name={open ? 'close' : 'menu'} />
            {open ? 'Close' : 'Menu'}
          </button>
        </div>
      </div>
    </header>
  );
}
