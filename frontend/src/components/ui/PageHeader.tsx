// Page title with an optional line of introduction.
export default function PageHeader({ title, lede }: { title: string; lede?: string }) {
  return (
    <div className="page-header">
      <h1>{title}</h1>
      {lede && <p className="lede">{lede}</p>}
    </div>
  );
}
