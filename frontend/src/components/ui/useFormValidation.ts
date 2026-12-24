'use client';

import { useEffect, useState } from 'react';
import { firstErrorKey, validateFields, type FieldErrors, type FieldChecks } from '@/lib/validation';

export function useFormValidation<Field extends string>() {
  // The public forms submit JSON. A native submission before hydration must not
  // copy a password, recipient or message into a query string.
  const [ready, setReady] = useState(false);
  useEffect(() => setReady(true), []);
  const [fieldErrors, setFieldErrors] = useState<FieldErrors<Field>>({});

  // Hides the message of a field as soon as it is edited.
  function clearField(field: Field) {
    if (fieldErrors[field]) setFieldErrors(previous => ({ ...previous, [field]: undefined }));
  }

  // Shows a message under every wrong field and moves the cursor to the first one.
  function validate(form: HTMLFormElement, checks: FieldChecks<Field>) {
    const errors = validateFields(checks);
    setFieldErrors(errors);
    const first = firstErrorKey(errors);
    if (!first) return true;

    const control = form.elements.namedItem(first);
    if (control instanceof HTMLElement) control.focus();
    return false;
  }

  return { ready, fieldErrors, clearField, validate };
}
