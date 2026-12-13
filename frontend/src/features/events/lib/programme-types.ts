// The four kinds of programme of the brief (heritage awareness, cultural activities, exhibitions, heritage walks),
// each as [code stored in the database, singular name, plural name for the filter].

export const PROGRAMME_TYPES = [
  ['awareness', 'Heritage awareness', 'Heritage awareness'],
  ['cultural', 'Cultural activity', 'Cultural activities'],
  ['exhibition', 'Exhibition', 'Exhibitions'],
  ['walk', 'Heritage walk', 'Heritage walks'],
] as const;

export function programmeLabel(type: string): string {
  return PROGRAMME_TYPES.find(([code]) => code === type)?.[1] ?? type;
}

export function isProgrammeType(value: string | undefined): value is (typeof PROGRAMME_TYPES)[number][0] {
  return PROGRAMME_TYPES.some(([code]) => code === value);
}
