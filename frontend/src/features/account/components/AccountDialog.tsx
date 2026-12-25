'use client';

import { useLayoutEffect, useRef } from 'react';
import { AccountIcon } from './Avatar';
import styles from './AccountSettings.module.css';

type Props = { title: string; open: boolean; onClose: () => void; children: React.ReactNode };

// The one window for the short forms of the account. What it holds stays in the page while it is closed,
// so a question that is half written is still there when it opens again.
export default function AccountDialog({ title, open, onClose, children }: Props) {
  const dialog = useRef<HTMLDialogElement>(null);
  // Before the next frame, or the window would show empty for a moment while it closes.
  useLayoutEffect(() => {
    const box = dialog.current;
    if (open && box && !box.open) {
      box.showModal();
      // The browser would start on the close button.
      box.querySelector<HTMLElement>('form :is(input:not([type=hidden], [type=file]), textarea)')?.focus();
    }
    if (!open && box?.open) box.close(); // Also gives the focus back to the button that opened it.
  }, [open]);

  // Never close while something is being sent.
  function close() {
    if (!dialog.current?.querySelector('form[aria-busy=true]')) onClose();
  }
  return (
    <dialog ref={dialog} className={styles.dialog} aria-label={title} onCancel={event => { event.preventDefault(); close(); }}>
      <h2>{title}</h2>
      <button type="button" className={styles.close} aria-label="Close" onClick={close}><AccountIcon name="close" /></button>
      {children}
    </dialog>
  );
}
