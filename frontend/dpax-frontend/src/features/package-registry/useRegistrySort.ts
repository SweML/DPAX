import { useState } from "react"
import type { SortDirection } from "./registrySort"

export function useRegistrySort<Column extends string>(
  initialColumn: Column,
  initialDirection: SortDirection = "ascending"
) {
  const [sort, setSort] = useState({
    column: initialColumn,
    direction: initialDirection,
  })

  function select(
    column: Column,
    defaultDirection: SortDirection = "ascending"
  ) {
    setSort((current) => ({
      column,
      direction:
        current.column === column
          ? current.direction === "ascending"
            ? "descending"
            : "ascending"
          : defaultDirection,
    }))
  }

  return { sort, select }
}
