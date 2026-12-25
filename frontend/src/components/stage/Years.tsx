import type { ReactNode } from 'react';

/** A list along a line: years of a place, stops of a walk, people of a team. The line fills while reading. */
export default function Years({ items, ordered = true }: {
  items: { title: string; label?: string; text: ReactNode; photo?: string }[]; ordered?: boolean;
}) {
  const List = ordered ? 'ol' : 'ul';
  return (
    <List className="years">
      {items.map((item, at) => (
        <li key={at} {...(item.photo ? { 'data-step': '', 'data-photo': item.photo } : {})}>
          <b>{item.title}</b>
          {item.label && <strong>{item.label}</strong>}
          <span>{item.text}</span>
        </li>
      ))}
    </List>
  );
}
