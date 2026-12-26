// Shared client-side form validators so every form surfaces clear, accessible inline errors.

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

export type FieldChecks<K extends string> = Record<K, () => string | undefined>;
export type FieldErrors<K extends string = string> = Partial<Record<K, string>>;

/** Checks that a required text field contains a visible character. Zero-width characters alone would show as a blank name. */
export function validateRequired(value: string, label: string): string | undefined {
  return /[^\s\p{Cf}\p{Cc}]/u.test(value) ? undefined : `${label} is required.`;
}

/** Checks that an email field is non-empty and matches standard address syntax. */
export function validateEmail(value: string): string | undefined {
  const trimmed = value.trim();
  if (!trimmed) return 'Email is required.';
  if (!EMAIL_PATTERN.test(trimmed)) return 'Enter a valid email address (for example, name@example.com).';
  return undefined;
}

/** Checks that a password is present and meets the minimum length requirement. */
export function validatePassword(value: string, minLength = 8): string | undefined {
  if (!value.trim()) return 'Password is required.';
  if (value.length < minLength) return `Password must be at least ${minLength} characters.`;
  return undefined;
}

/** Says why nobody can log in here. Without cookies the server would create the session and the browser would drop it. */
export function cookieProblem(): string {
  // navigator.cookieEnabled stays true when a browser setting blocks cookies, so write one and read it back.
  document.cookie = 'ht_check=1; path=/; SameSite=Lax';
  const kept = document.cookie.includes('ht_check=1');
  document.cookie = 'ht_check=; path=/; SameSite=Lax; max-age=0';
  return kept ? '' : 'Your browser blocks cookies, so you cannot log in here. Allow cookies for this site, then try again.';
}

/** Runs a map of field validators and returns only the fields with error messages. */
export function validateFields<K extends string>(
  checks: FieldChecks<K>,
): FieldErrors<K> {
  const errors: FieldErrors<K> = {};
  for (const key of Object.keys(checks) as K[]) {
    const message = checks[key]();
    if (message) errors[key] = message;
  }
  return errors;
}

/** Returns the first field key that has a validation error, preserving insertion order. */
export function firstErrorKey<K extends string>(errors: FieldErrors<K>): K | undefined {
  return (Object.keys(errors) as K[]).find((key) => Boolean(errors[key]));
}
