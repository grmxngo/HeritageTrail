// The four kinds of programme of the brief (heritage awareness, cultural activities, exhibitions, heritage walks),
// derived from shared/contracts/domain.json as [code, singular, plural].
import { EVENT_TYPE_DEFS } from '@/lib/domain-contracts';

export const EVENT_TYPES = EVENT_TYPE_DEFS.map(
  (item) => [item.code, item.singular, item.plural] as const,
);

export function eventTypeLabel(type: string): string {
  return EVENT_TYPES.find(([code]) => code === type)?.[1] ?? type;
}

export function isEventType(value: string | undefined): value is (typeof EVENT_TYPES)[number][0] {
  return EVENT_TYPES.some(([code]) => code === value);
}
