// The whole text, one paragraph per line as staff typed it. Nothing is folded away: the guide is what the
// visitor came to read.
export default function ReadingText({ text }: { text: string }) {
  return <>{text.split('\n').map(line => line.trim()).filter(Boolean).map((line, at) => <p key={at}>{line}</p>)}</>;
}
