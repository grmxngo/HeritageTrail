'use client';

import { useEffect, useRef, useState, type InputHTMLAttributes } from 'react';

type Props = InputHTMLAttributes<HTMLInputElement> & {
  name: string;
  label: string;
  error?: string;
  errorId: string;
};

// Required text field with its label. Screen readers announce the error together with the field.
// A password can be shown while it is typed, so no form needs to ask for it twice.
export default function RequiredInput({ name, label, error, errorId, type, ...input }: Props) {
  const [shown, setShown] = useState(false);
  const field = useRef<HTMLInputElement>(null);
  const password = type === 'password';

  // Hide it again before it is sent, so the browser saves it as a password and nobody reads it from the screen.
  useEffect(() => {
    const form = field.current?.form;
    if (!password || !form) return;
    const hide = () => setShown(false);
    form.addEventListener('submit', hide);
    return () => form.removeEventListener('submit', hide);
  }, [password]);

  const control = <input {...input} ref={field} type={shown ? 'text' : type} id={name} name={name} required className="field-control"
    aria-invalid={error ? 'true' : undefined} aria-describedby={error ? errorId : undefined}
    {...(password ? { autoCapitalize: 'none', spellCheck: false } : null)} />;
  return (
    <div>
      <label htmlFor={name} className="field-label">{label}</label>
      {password ? <span className="field-password">
        {control}
        <button type="button" aria-controls={name} aria-label={(shown ? 'Hide ' : 'Show ') + 'password'} onClick={() => setShown(!shown)}>{shown ? 'Hide' : 'Show'}</button>
      </span> : control}
      {error && <p id={errorId} className="field-error">{error}</p>}
    </div>
  );
}
