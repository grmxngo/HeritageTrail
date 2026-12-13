// Maximum input lengths read directly from the single shared contract registry (shared/contracts/fields.json).
import contracts from '../../../shared/contracts/fields.json';

type FieldContract = {
  page: string;
  field: string;
  max: number;
};

const registry = new Map<string, number>(
  (contracts as FieldContract[]).map((entry) => [`${entry.page}:${entry.field}`, entry.max]),
);

/** Returns the maximum character length defined for `(page, field)` in `shared/contracts/fields.json`. */
export function fieldMax(page: string, field: string): number {
  const max = registry.get(`${page}:${field}`);
  if (max === undefined) {
    throw new Error(`Missing field limit contract for (${page}, ${field}).`);
  }
  return max;
}

export const FIELD_LIMITS = {
  register: {
    name: fieldMax('/register', 'name'),
    email: fieldMax('/register', 'email'),
    password: fieldMax('/register', 'password'),
    occupation: fieldMax('/register', 'occupation'),
    phone: fieldMax('/register', 'phone'),
    address: fieldMax('/register', 'address'),
    organization: fieldMax('/register', 'organization'),
  },
  login: {
    email: fieldMax('/login', 'email'),
    password: fieldMax('/login', 'password'),
  },
  sites: {
    q: fieldMax('/sites', 'q'),
  },
  siteInvite: {
    email: fieldMax('/sites/:siteSlug', 'email'),
  },
  contact: {
    name: fieldMax('/contact', 'name'),
    email: fieldMax('/contact', 'email'),
    message: fieldMax('/contact', 'message'),
  },
  account: {
    subject: fieldMax('/account', 'subject'),
    message: fieldMax('/account', 'message'),
  },
} as const;
