'use client';

import { useState } from 'react';
import { firstErrorKey, validateFields, type FieldErrors, type FieldChecks } from '@/lib/validation';

export function useFormValidation<Field extends string>() {
  const [fieldErrors, setFieldErrors] = useState<FieldErrors<Field>>({});

  function clearField(field: Field) {
    if (fieldErrors[field]) setFieldErrors(previous => ({ ...previous, [field]: undefined }));
  }

  function validate(form: HTMLFormElement, checks: FieldChecks<Field>) {
    const errors = validateFields(checks);
    setFieldErrors(errors);
    const first = firstErrorKey(errors);
    if (!first) return true;

    const control = form.elements.namedItem(first);
    if (control instanceof HTMLElement) control.focus();
    return false;
  }

  return { fieldErrors, clearField, validate };
}
