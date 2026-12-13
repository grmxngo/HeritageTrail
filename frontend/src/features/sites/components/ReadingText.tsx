// A long text that opens gently: the first sentence is shown, the rest folds away behind a "Read more" line.
// Short texts are shown whole. Keeps pages calm while keeping every word reachable.

export default function ReadingText({
  text,
  label,
}: {
  text: string;
  label: string;
}) {
  // Where the first sentence ends (a full stop followed by a space); -1 when there is only one sentence.
  const boundary = text.indexOf('. ');
  if (boundary < 0 || text.length < 420) return <p>{text}</p>;
  return (
    <>
      <p>{text.slice(0, boundary + 1)}</p>
      <details>
        <summary>{label}</summary>
        <p>{text.slice(boundary + 2)}</p>
      </details>
    </>
  );
}
