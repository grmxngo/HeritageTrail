// The first paragraph of an article, set larger as an introduction.

export default function Lead({ children }: { children: React.ReactNode }) {
  return <p className="lead-line">{children}</p>;
}
