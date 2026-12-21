export type SortDirection = "ascending" | "descending"

const registryDate = new Intl.DateTimeFormat(undefined, {
  dateStyle: "medium",
})

export function publishedTimestamp(value?: string | null) {
  if (!value) return undefined
  const timestamp = Date.parse(value)
  return Number.isFinite(timestamp) ? timestamp : undefined
}

export function formatPublishedDate(value?: string | null) {
  const timestamp = publishedTimestamp(value)
  return timestamp === undefined ? undefined : registryDate.format(timestamp)
}

export function compareOptional<T>(
  left: T | undefined,
  right: T | undefined,
  compare: (left: T, right: T) => number,
  direction: SortDirection
) {
  if (left === undefined) return right === undefined ? 0 : 1
  if (right === undefined) return -1
  return direction === "ascending" ? compare(left, right) : compare(right, left)
}

export function compareNormalizedVersions(left: string, right: string) {
  const [leftCore, ...leftSuffix] = left.split("-")
  const [rightCore, ...rightSuffix] = right.split("-")
  const leftParts = leftCore.split(".").map(Number)
  const rightParts = rightCore.split(".").map(Number)

  for (let index = 0; index < 4; index++) {
    const difference = (leftParts[index] ?? 0) - (rightParts[index] ?? 0)
    if (difference) return difference
  }

  if (!leftSuffix.length || !rightSuffix.length) {
    return rightSuffix.length - leftSuffix.length
  }

  const leftLabels = leftSuffix.join("-").toLowerCase().split(".")
  const rightLabels = rightSuffix.join("-").toLowerCase().split(".")
  for (
    let index = 0;
    index < Math.min(leftLabels.length, rightLabels.length);
    index++
  ) {
    const a = leftLabels[index]
    const b = rightLabels[index]
    if (a === b) continue

    // NuGet compares digit-only release labels numerically when they fit in an Int32.
    const aIsNumeric = /^\d+$/.test(a) && Number(a) <= 2_147_483_647
    const bIsNumeric = /^\d+$/.test(b) && Number(b) <= 2_147_483_647
    if (aIsNumeric && bIsNumeric) {
      const difference = Number(a) - Number(b)
      if (difference) return difference
      continue
    }
    if (aIsNumeric !== bIsNumeric) return aIsNumeric ? -1 : 1
    return a < b ? -1 : 1
  }
  return leftLabels.length - rightLabels.length
}
