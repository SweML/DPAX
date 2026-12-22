import { ArrowDown, ArrowUp } from "lucide-react"
import { formatPublishedDate, type SortDirection } from "./registrySort"

export function PublishedDate({ value }: { value?: string | null }) {
  const date = formatPublishedDate(value)
  return date ? <time dateTime={value ?? undefined}>{date}</time> : "—"
}

export function SortControl<Key extends string>({
  columns,
  sort,
  select,
}: {
  columns: readonly { key: Key; label: string }[]
  sort: { column: Key; direction: SortDirection }
  select: (column: Key, direction?: SortDirection) => void
}) {
  const ascending = sort.direction === "ascending"
  return (
    <div className="flex h-10 border bg-card">
      <select
        className="min-w-0 bg-card px-2"
        aria-label="Sort by"
        value={sort.column}
        onChange={(event) => {
          const key = event.target.value as Key
          select(
            key,
            key === "published" || key === "downloads" || key === "version"
              ? "descending"
              : "ascending"
          )
        }}
      >
        {columns.map((c) => (
          <option key={c.key} value={c.key}>
            {c.label}
          </option>
        ))}
      </select>
      <button
        className="border-l px-2"
        aria-label={ascending ? "Sort descending" : "Sort ascending"}
        onClick={() => select(sort.column)}
      >
        {ascending ? <ArrowUp size={16} /> : <ArrowDown size={16} />}
      </button>
    </div>
  )
}
