/** Links to the sections of a page. The row stays under the header and marks where the reader is. */
export default function Sections({ items, title, label }: { items: { id: string; name: string }[]; title?: string; label: string }) {
  return (
    <nav className="sections" aria-label={label}>
      {title && <b>{title}</b>}
      {items.map(({ id, name }) => <a key={id} href={'#' + id}>{name}</a>)}
      <i aria-hidden="true" />
    </nav>
  );
}
