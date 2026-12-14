// The four kinds of programme of the brief (heritage awareness, cultural activities, exhibitions, heritage walks),
// derived from shared/contracts/domain.json as [code, singular, plural].
import { PROGRAMME_TYPE_DEFS } from '@/lib/domain-contracts';

export const PROGRAMME_TYPES = PROGRAMME_TYPE_DEFS.map(
  (item) => [item.code, item.singular, item.plural] as const,
);

export function programmeLabel(type: string): string {
  return PROGRAMME_TYPES.find(([code]) => code === type)?.[1] ?? type;
}

export function isProgrammeType(value: string | undefined): value is (typeof PROGRAMME_TYPES)[number][0] {
  return PROGRAMME_TYPES.some(([code]) => code === value);
}
