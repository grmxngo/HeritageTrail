const day = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', timeZone: 'UTC' });

// Staff write one step per line, as "07:15 — East side of the outer gallery." The time becomes the heading of the step.
// A programme of several days has a date before each time: "2027-03-10 07:30 — Meet at the gate."
export function itineraryStep(step: string) {
  const [, date, time, text] = step.match(/^(?:(\d{4}-\d{2}-\d{2})\s+)?(\d{1,2}:\d{2})\s*[—–-]\s*(.+)$/) ?? [];
  if (!time) return { text: step };
  return { time: date && !Number.isNaN(Date.parse(date)) ? `${day.format(new Date(date))}, ${time}` : time, text };
}
