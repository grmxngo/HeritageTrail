// Staff write one step per line, as "07:15 — East side of the outer gallery." The time becomes the heading of the step.
export function itineraryStep(step: string) {
  const [, time, text] = step.match(/^(\d{1,2}:\d{2})\s*[—–-]\s*(.+)$/) ?? [];
  return time ? { time, text } : { text: step };
}
