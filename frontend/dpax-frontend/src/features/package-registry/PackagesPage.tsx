import { useState } from "react"
import { Search, KeyRound, Users, Box } from "lucide-react"
import { DpaxBrand } from "@/components/DpaxBrand"
import { AccountMenu } from "@/features/auth/AccountMenu"
import type { SessionUser } from "@/features/auth/identityApi"
import { PackagePage, VersionPage } from "./PackagePage"
import { getPackages } from "./registryApi"
import { RegistryNotice } from "./RegistryNotice"
import { SortControl } from "./RegistryTable"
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
    <div className="console">
      <header className="flex h-18 items-center gap-3 border-b bg-card px-4 sm:px-7">
        <a className="mr-auto" href="/packages">
          <DpaxBrand />
        </a>
        <AccountMenu user={user} signingOut={signingOut} onSignOut={signOut} />
      </header>
      <div className="grid min-h-[calc(100dvh-4.5rem)] grid-rows-[auto_1fr] lg:grid-cols-[184px_minmax(0,1fr)] lg:grid-rows-1">
        <nav className="registry-nav" aria-label="Main">
          <a aria-current="page" href="/packages">
            <Box />
            Packages
          </a>
          <button disabled>
            <KeyRound />
            API keys
          </button>
          <button disabled>
            <Users />
            Users
          </button>
        </nav>
        <main className="mx-auto w-[92%] max-w-[1140px] min-w-0 py-7">
          {signOutError && (
            <p role="alert" className="mb-4 text-destructive">
              Could not sign out. Please try again.
            </p>
          )}
          {packageId && versionId ? (
            <VersionPage
              packageId={packageId}
              versionId={versionId}
              isAdmin={user.isAdmin}
              onSessionExpired={onSessionExpired}
            />
          ) : (
            <PackageList
              packageId={packageId}
              onSessionExpired={onSessionExpired}
            />
          )}
        </main>
      </div>
    </div>
  )
}

function PackageList({
  packageId,
  onSessionExpired,
}: Pick<PackagesPageProps, "packageId" | "onSessionExpired">) {
  const [selection, setSelection] = useState(packageId)
  const [history, setHistory] = useState(Boolean(packageId))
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

  const selected = packages.find((p) => p.id === selection) ?? packages[0]
  function choose(id?: string) {
    setSelection(id)
    window.history.replaceState(
      null,
      "",
      id ? "/packages/" + encodeURIComponent(id) : "/packages"
    )
  }
  return (
    <>
      <div className="mb-6 flex items-center gap-3">
        <h1 className="text-[35px] font-bold tracking-[-0.055em]">Packages</h1>
        {state.status === "ready" && (
          <span className="bg-muted px-2 py-1">{packages.length}</span>
        )}
      </div>
      <div className="mb-6 flex flex-wrap items-center gap-2">
        <label className="mr-auto flex h-10 w-full items-center gap-2 border bg-card px-3 focus-within:ring-1 sm:w-76">
          <Search size={16} />
          <input
            className="min-w-0 flex-1 outline-none"
            type="search"
            aria-label="Filter packages"
            placeholder="Search packages, authors, versions…"
            value={filter}
            onChange={(e) => {
              setFilter(e.target.value)
              choose()
            }}
          />
        </label>
        <div className="flex">
          {["all", "listed", "unlisted"].map((value) => (
            <button
              key={value}
              aria-pressed={listing === value}
              className="h-10 px-2 capitalize hover:bg-muted aria-pressed:bg-primary aria-pressed:text-primary-foreground sm:px-4"
              onClick={() => {
                setListing(value)
                choose()
              }}
            >
              {value}
            </button>
          ))}
        </div>
        <SortControl columns={packageColumns} sort={sort} select={select} />
        {(filter || listing !== "all") && (
          <button
            className="underline"
            onClick={() => {
              setFilter("")
              setListing("all")
            }}
          >
            Clear filters
          </button>
        )}
      </div>
      {state.status === "ready" &&
      selection &&
      !packages.some((p) => p.id === selection) ? (
        <RegistryNotice item="the package" status="missing" onRetry={retry} />
      ) : selected ? (
        <div className="package-split">
          <div className="package-list">
            {packages.map((p) => (
              <button
                key={p.id}
                aria-pressed={selected.id === p.id}
                onClick={() => choose(p.id)}
              >
                <Box size={18} className="shrink-0" />
                <span className="min-w-0 flex-1 font-semibold wrap-anywhere">
                  {p.name}
                </span>
                <code className="max-w-[44%] text-right wrap-anywhere">
                  {p.version?.version ?? "Unlisted"}
                </code>
              </button>
            ))}
          </div>
          <PackagePage
            key={selected.id}
            item={selected}
            history={history}
            setHistory={setHistory}
            onSessionExpired={onSessionExpired}
          />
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
