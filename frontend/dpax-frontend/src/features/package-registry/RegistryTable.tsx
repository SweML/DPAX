import { ArrowDown, ArrowUp, ChevronsUpDown } from "lucide-react"
import { formatPublishedDate, type SortDirection } from "./registrySort"

export function PublishedDate({ value }: { value?: string | null }) {
  const date = formatPublishedDate(value)
  return date ? <time dateTime={value ?? undefined}>{date}</time> : "—"
}

export function SortableHeader({
  label,
  direction,
  onSort,
}: {
  label: string
  direction?: SortDirection
  onSort: () => void
}) {
  const Indicator =
    direction === "ascending"
      ? ArrowUp
      : direction === "descending"
        ? ArrowDown
        : ChevronsUpDown

  return (
    <th scope="col" aria-sort={direction} className="p-0 text-left">
      <button
        type="button"
        onClick={onSort}
        className="flex w-full items-center gap-1.5 px-3 py-2 text-left text-xs font-semibold whitespace-nowrap text-[#4f5149] hover:bg-[#ebe4d9] focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-[#b95a31]"
      >
        {label}
        <Indicator
          size={13}
          className={direction ? "text-[#9b4826]" : "text-[#756d62]"}
          aria-hidden="true"
        />
      </button>
    </th>
  )
}
