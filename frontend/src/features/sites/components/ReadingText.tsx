// The whole text, one paragraph per line as staff typed it. Nothing is folded away: the guide is what the
// visitor came to read. "lead" sets the first paragraph larger.
export default function ReadingText({ text, lead = false }: { text: string; lead?: boolean }) {
  return <>{text.split('\n').map(line => line.trim()).filter(Boolean).map((line, at) =>
    <p key={at} className={lead && at === 0 ? 'lead-line' : undefined}>{line}</p>)}</>;
}
