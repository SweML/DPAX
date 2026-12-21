import { useState } from "react"
import { LogOut, Search } from "lucide-react"
import { DpaxBrand } from "@/components/DpaxBrand"
import { Button } from "@/components/ui/button"
import type { SessionUser } from "@/features/auth/identityApi"
import { PackagePage } from "./PackagePage"
import { getPackages } from "./registryApi"
import { RegistryNotice } from "./RegistryNotice"
import { PublishedDate, SortableHeader } from "./RegistryTable"
import {
  compareNormalizedVersions,
  compareOptional,
  publishedTimestamp,
} from "./registrySort"
import { useRegistryData } from "./useRegistryData"
import { useRegistrySort } from "./useRegistrySort"

const textOrder = new Intl.Collator(undefined, { sensitivity: "base" })
const packageColumns = [
  { key: "name", label: "Package" },
  { key: "version", label: "Latest listed" },
  { key: "authors", label: "Authors" },
  { key: "published", label: "Published" },
] as const

type PackagesPageProps = {
  user: SessionUser
  packageId?: string
  versionId?: string
  onSignOut: () => Promise<void>
  onSessionExpired: () => void
}

export function PackagesPage({
  user,
  packageId,
  versionId,
  onSignOut,
  onSessionExpired,
}: PackagesPageProps) {
  const [signingOut, setSigningOut] = useState(false)
  const [signOutError, setSignOutError] = useState(false)

  async function signOut() {
    setSigningOut(true)
    setSignOutError(false)
    try {
      await onSignOut()
    } catch {
      setSignOutError(true)
    } finally {
      setSigningOut(false)
    }
  }

  return (
    <>
      <header className="border-b border-[#e5e0d6] bg-[#fffefa]">
        <div className="mx-auto flex min-h-17 max-w-6xl items-center justify-between gap-4 px-5 sm:px-8">
          <a href="/packages" aria-label="Dpax packages">
            <DpaxBrand />
          </a>
          <div className="flex min-w-0 items-center gap-3">
            <span className="hidden truncate text-sm text-[#62655d] sm:block">
              {user.email ?? user.userName}
            </span>
            <Button
              variant="outline"
              onClick={signOut}
              disabled={signingOut}
              className="shrink-0 rounded-lg"
            >
              <LogOut aria-hidden="true" />
              {signingOut ? "Signing out…" : "Sign out"}
            </Button>
          </div>
        </div>
      </header>
      <main className="mx-auto max-w-6xl px-5 py-8 sm:px-8 sm:py-11">
        {signOutError && (
          <p role="alert" className="mb-4 text-sm text-red-700">
            Could not sign out. Please try again.
          </p>
        )}
        {packageId ? (
          <PackagePage
            packageId={packageId}
            versionId={versionId}
            isAdmin={user.isAdmin}
            onSessionExpired={onSessionExpired}
          />
        ) : (
          <PackageList onSessionExpired={onSessionExpired} />
        )}
      </main>
    </>
  )
}

function PackageList({ onSessionExpired }: { onSessionExpired: () => void }) {
  const { state, retry } = useRegistryData(getPackages, onSessionExpired)
  const [filter, setFilter] = useState("")
  const [listing, setListing] = useState("all")
  const { sort, select } =
    useRegistrySort<(typeof packageColumns)[number]["key"]>("name")
  const query = filter.trim().toLowerCase()
  const packages =
    state.status === "ready"
      ? state.data
          .filter(
            (item) =>
              (listing === "all" ||
                (listing === "listed") === Boolean(item.version)) &&
              [
                item.name,
                item.version?.version,
                item.version?.title,
                item.version?.authors,
              ].some((field) => field?.toLowerCase().includes(query))
          )
          .sort((left, right) => {
            switch (sort.column) {
              case "name":
                return compareOptional(
                  left.name,
                  right.name,
                  textOrder.compare,
                  sort.direction
                )
              case "version":
                return compareOptional(
                  left.version?.version,
                  right.version?.version,
                  compareNormalizedVersions,
                  sort.direction
                )
              case "authors":
                return compareOptional(
                  left.version?.authors,
                  right.version?.authors,
                  textOrder.compare,
                  sort.direction
                )
              case "published":
                return compareOptional(
                  publishedTimestamp(left.version?.publishedAtUtc),
                  publishedTimestamp(right.version?.publishedAtUtc),
                  (a, b) => a - b,
                  sort.direction
                )
            }
          })
      : []

  return (
    <>
      <div className="mb-4 flex flex-wrap items-end justify-between gap-4">
        <h1 className="text-[38px] leading-none font-semibold tracking-[-0.06em]">
          Packages
        </h1>
        <div className="flex w-full flex-wrap gap-2 sm:w-auto">
          <label className="flex h-9 min-w-40 flex-1 items-center gap-2 rounded-md border border-[#dfd9cf] bg-[#fffefa] px-3 text-[#69675f] focus-within:ring-2 focus-within:ring-[#b95a31] sm:w-56 sm:flex-none">
            <Search size={16} aria-hidden="true" />
            <input
              type="search"
              aria-label="Filter packages"
              placeholder="Filter packages"
              value={filter}
              onChange={(event) => setFilter(event.target.value)}
              className="min-w-0 flex-1 text-sm text-[#20231f] outline-none"
            />
          </label>
          <select
            aria-label="Package listing status"
            value={listing}
            onChange={(event) => setListing(event.target.value)}
            className="h-9 max-w-full rounded-md border border-[#dfd9cf] bg-[#fffefa] px-2 text-sm text-[#4f5149] focus-visible:outline-2 focus-visible:outline-[#b95a31]"
          >
            <option value="all">Any listing status</option>
            <option value="listed">Has listed versions</option>
            <option value="unlisted">No listed versions</option>
          </select>
          {(filter || listing !== "all") && (
            <Button
              variant="ghost"
              size="sm"
              className="h-9"
              onClick={() => {
                setFilter("")
                setListing("all")
              }}
            >
              Clear filters
            </Button>
          )}
        </div>
      </div>
      {state.status === "ready" && packages.length > 0 ? (
        <div className="overflow-x-auto rounded-lg border border-[#e5e0d6] bg-[#fffefa]">
          <table className="w-full min-w-[33rem] table-fixed text-sm">
            <colgroup>
              <col />
              <col className="w-[22%]" />
              <col className="w-[25%]" />
              <col className="w-29" />
            </colgroup>
            <thead className="border-b border-[#e5e0d6] bg-[#f0ebe2]">
              <tr>
                {packageColumns.map((column) => (
                  <SortableHeader
                    key={column.key}
                    label={column.label}
                    direction={
                      sort.column === column.key ? sort.direction : undefined
                    }
                    onSort={() =>
                      select(
                        column.key,
                        column.key === "published" ? "descending" : "ascending"
                      )
                    }
                  />
                ))}
              </tr>
            </thead>
            <tbody className="divide-y divide-[#eee8de]">
              {packages.map((item) => (
                <tr key={item.id} className="hover:bg-[#fcf7ee]">
                  <th scope="row" className="p-0 text-left">
                    <a
                      href={`/packages/${encodeURIComponent(item.id)}`}
                      className="block px-3 py-2 font-semibold wrap-anywhere text-[#87401f] hover:underline focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-[#b95a31]"
                    >
                      {item.name}
                    </a>
                  </th>
                  <td className="px-3 py-1.5 wrap-anywhere text-[#4f5149]">
                    {item.version ? (
                      <code className="text-[13px]">
                        {item.version.version}
                      </code>
                    ) : (
                      <span className="text-xs">Unlisted</span>
                    )}
                  </td>
                  <td
                    className="truncate px-3 py-1.5 text-[#55574f]"
                    title={item.version?.authors}
                  >
                    {item.version?.authors ?? "—"}
                  </td>
                  <td className="px-3 py-1.5 text-xs whitespace-nowrap text-[#55574f]">
                    <PublishedDate value={item.version?.publishedAtUtc} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : (
        <RegistryNotice
          status={state.status === "ready" ? "empty" : state.status}
          item="packages"
          emptyMessage={
            query || listing !== "all"
              ? "No packages match your filter."
              : "No packages have been published."
          }
          onRetry={retry}
        />
      )}
    </>
  )
}
