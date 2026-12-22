import type { InputHTMLAttributes } from 'react';

type Props = InputHTMLAttributes<HTMLInputElement> & {
  name: string;
  label: string;
  error?: string;
  errorId: string;
};

// Required text field with its label. Screen readers announce the error together with the field.
export default function RequiredInput({ name, label, error, errorId, ...input }: Props) {
  return (
    <div>
      <label htmlFor={name} className="field-label">{label}</label>
      <input {...input} id={name} name={name} required className="field-control"
        aria-invalid={error ? 'true' : undefined} aria-describedby={error ? errorId : undefined} />
      {error && <p id={errorId} className="field-error">{error}</p>}
    </div>
  );
}
