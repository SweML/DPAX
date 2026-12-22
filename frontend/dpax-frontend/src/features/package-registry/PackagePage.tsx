import { useCallback, useState } from "react"
import { ArrowLeft, ArrowUpRight, Plus, Minus } from "lucide-react"
import { Button } from "@/components/ui/button"
import { RegistryNotice } from "./RegistryNotice"
import { PublishedDate, SortControl } from "./RegistryTable"
import {
  compareNormalizedVersions,
  compareOptional,
  formatPublishedDate,
  publishedTimestamp,
} from "./registrySort"
import {
  getPackage,
  getVersion,
  getVersions,
  setVersionListing,
  type PackageDetails,
  type PackageSummary,
  type PackageVersionDetails,
} from "./registryApi"
import { useRegistryData } from "./useRegistryData"
import { useRegistrySort } from "./useRegistrySort"

const numberFormat = new Intl.NumberFormat()
const versionColumns = [
  { key: "version", label: "Version" },
  { key: "status", label: "Status" },
  { key: "published", label: "Published" },
  { key: "downloads", label: "Downloads" },
] as const

function revealRelease(element: HTMLDivElement | null) {
  if (!element) return
  const panel = element.closest(".panel-scroll")
  if (panel) {
    const overflow =
      element.getBoundingClientRect().bottom -
      panel.getBoundingClientRect().bottom
    if (overflow > 0) panel.scrollTop += overflow
  }
}
function ListingStatus({ listed }: { listed: boolean }) {
  return <span className="text-xs">{listed ? "Listed" : "Unlisted"}</span>
}
function Install({ name, version }: { name: string; version: string }) {
  return (
    <div className="my-4">
      <p className="mb-2 text-muted-foreground">Install with .NET CLI</p>
      <code className="block bg-background p-3 wrap-anywhere">
        dotnet add package {name} --version {version}
      </code>
    </div>
  )
}

export function PackagePage({
  item,
  history,
  setHistory,
  onSessionExpired,
}: {
  item: PackageSummary
  history: boolean
  setHistory: (value: boolean) => void
  onSessionExpired: () => void
}) {
  const packageId = item.id
  const packagePath = "/packages/" + encodeURIComponent(packageId)
  const loadPackage = useCallback(
    (signal: AbortSignal) => getPackage(packageId, signal),
    [packageId]
  )
  const loadVersions = useCallback(
    (signal: AbortSignal) => getVersions(packageId, signal),
    [packageId]
  )
  const details = useRegistryData(loadPackage, onSessionExpired)
  const { state, retry } = useRegistryData(loadVersions, onSessionExpired)
  const [listing, setListing] = useState("all")
  const [expanded, setExpanded] = useState<string>()
  const { sort, select } = useRegistrySort<
    (typeof versionColumns)[number]["key"]
  >("version", "descending")
  const versions =
    state.status === "ready"
      ? state.data
          .filter(
            (version) =>
              listing === "all" || (listing === "listed") === version.isListed
          )
          .sort((left, right) => {
            switch (sort.column) {
              case "version":
                return compareOptional(
                  left.version,
                  right.version,
                  compareNormalizedVersions,
                  sort.direction
                )
              case "status":
                return compareOptional(
                  Number(!left.isListed),
                  Number(!right.isListed),
                  (a, b) => a - b,
                  sort.direction
                )
              case "published":
                return compareOptional(
                  publishedTimestamp(left.publishedAtUtc),
                  publishedTimestamp(right.publishedAtUtc),
                  (a, b) => a - b,
                  sort.direction
                )
              case "downloads":
                return compareOptional(
                  left.downloadCount ?? undefined,
                  right.downloadCount ?? undefined,
                  (a, b) => a - b,
                  sort.direction
                )
            }
          })
      : []

  return (
    <section className="package-panel" aria-label="Package details">
      <div>
        <h2
          className="truncate font-sans text-xl font-semibold"
          title={item.name}
        >
          {item.name}
        </h2>
        <p
          className="truncate text-muted-foreground"
          title={item.version?.title ?? undefined}
        >
          {item.version?.title || item.version?.authors || "No listed versions"}
        </p>
        <div className="mt-3 flex gap-5 border-b">
          <button
            className="py-3 aria-pressed:border-b-2"
            aria-pressed={!history}
            onClick={() => setHistory(false)}
          >
            Overview
          </button>
          <button
            className="py-3 aria-pressed:border-b-2"
            aria-pressed={history}
            onClick={() => setHistory(true)}
          >
            Versions
            {state.status === "ready" ? " (" + state.data.length + ")" : ""}
          </button>
        </div>
      </div>
      <div className="panel-scroll" key={history ? "history" : "overview"}>
        {!history ? (
          details.state.status === "ready" ? (
            <LatestRelease
              name={item.name}
              version={details.state.data.version}
              packagePath={packagePath}
            />
          ) : (
            <RegistryNotice
              status={details.state.status}
              item="the package"
              onRetry={details.retry}
            />
          )
        ) : (
          <>
            <div className="my-3 flex flex-wrap justify-between gap-2">
              <select
                className="border bg-card px-2"
                aria-label="Version listing status"
                value={listing}
                onChange={(e) => setListing(e.target.value)}
              >
                <option value="all">All versions</option>
                <option value="listed">Listed</option>
                <option value="unlisted">Unlisted</option>
              </select>
              <SortControl
                columns={versionColumns}
                sort={sort}
                select={select}
              />
            </div>
            {state.status === "ready" && versions.length ? (
              versions.map((version) => {
                const open = expanded === version.id
                return (
                  <div className="border-b" key={version.id}>
                    <button
                      className="grid w-full grid-cols-[1fr_auto] items-center gap-1 px-2 py-3 text-left hover:bg-muted aria-expanded:bg-muted"
                      aria-expanded={open}
                      onClick={() => setExpanded(open ? undefined : version.id)}
                    >
                      <strong className="flex items-center gap-2 wrap-anywhere">
                        {open ? <Minus size={14} /> : <Plus size={14} />}
                        {version.version}
                      </strong>
                      <span className="text-right">
                        <ListingStatus listed={version.isListed} />
                      </span>
                      <span className="text-xs text-muted-foreground">
                        <PublishedDate value={version.publishedAtUtc} />
                      </span>
                      <span className="text-right text-xs text-muted-foreground">
                        {version.downloadCount == null
                          ? "—"
                          : numberFormat.format(version.downloadCount)}{" "}
                        downloads
                      </span>
                    </button>
                    {open && (
                      <div ref={revealRelease} className="pb-4">
                        <Install name={item.name} version={version.version} />
                        <a
                          className="inline-flex items-center gap-1 underline"
                          href={
                            packagePath +
                            "/versions/" +
                            encodeURIComponent(version.id)
                          }
                        >
                          Version details <ArrowUpRight size={14} />
                        </a>
                      </div>
                    )}
                  </div>
                )
              })
            ) : (
              <RegistryNotice
                status={state.status === "ready" ? "empty" : state.status}
                item="versions"
                emptyMessage={
                  listing === "all"
                    ? "No versions have been published."
                    : "No versions match your filter."
                }
                onRetry={retry}
              />
            )}
          </>
        )}
      </div>
    </section>
  )
}
function LatestRelease({
  name,
  version,
  packagePath,
}: {
  name: string
  version: PackageDetails["version"]
  packagePath: string
}) {
  return (
    <aside aria-labelledby="latest-release-heading">
      <div className="mt-3 flex h-[34px] items-center">
        <h2
          id="latest-release-heading"
          className="text-xs font-semibold text-muted-foreground"
        >
          Latest listed version
        </h2>
      </div>
      {version ? (
        <div className="pt-4">
          {version.id ? (
            <a
              href={`${packagePath}/versions/${encodeURIComponent(version.id)}`}
              className="mb-2 inline-flex max-w-full items-center gap-1.5 text-sm wrap-anywhere text-primary hover:underline"
            >
              <code>{version.normalizedVersion ?? version.version}</code>
              <ArrowUpRight size={13} className="shrink-0" aria-hidden="true" />
            </a>
          ) : (
            <code className="mb-2 block text-sm wrap-anywhere">
              {version.version}
            </code>
          )}
          {version.title && (
            <p className="text-base font-semibold wrap-anywhere">
              {version.title}
            </p>
          )}
          {version.description && (
            <p className="mt-1 mb-4 text-sm leading-relaxed wrap-anywhere text-muted-foreground">
              {version.description}
            </p>
          )}
          <Install name={name} version={version.version} />
          <VersionMetadata
            version={version}
            authors={version.authors}
            compact
          />
        </div>
      ) : (
        <p className="pt-4 text-sm text-muted-foreground">
          No versions are currently listed.
        </p>
      )}
    </aside>
  )
}

export function VersionPage({
  packageId,
  versionId,
  isAdmin,
  onSessionExpired,
}: {
  packageId: string
  versionId: string
  isAdmin: boolean
  onSessionExpired: () => void
}) {
  const packagePath = "/packages/" + encodeURIComponent(packageId)
  const load = useCallback(
    (signal: AbortSignal) => getVersion(packageId, versionId, signal),
    [packageId, versionId]
  )
  const { state, retry } = useRegistryData(load, onSessionExpired)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState("")
  const [statusMessage, setStatusMessage] = useState("")

  async function changeListing(listed: boolean) {
    setBusy(true)
    setError("")
    setStatusMessage("")
    try {
      if (await setVersionListing(packageId, versionId, listed)) {
        setStatusMessage(listed ? "Version listed." : "Version unlisted.")
        retry()
      } else {
        onSessionExpired()
      }
    } catch (error) {
      setError(
        error instanceof Error
          ? error.message
          : "Could not change listing status."
      )
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <a
        href={packagePath}
        className="mb-3 flex items-center gap-2 text-sm font-semibold wrap-anywhere text-primary hover:underline"
      >
        <ArrowLeft size={16} />
        {state.status === "ready" && state.data.packageName
          ? `${state.data.packageName} versions`
          : "Versions"}
      </a>
      <p role="status" className="sr-only">
        {statusMessage}
      </p>
      {state.status !== "ready" ? (
        <RegistryNotice
          status={state.status}
          item="the version"
          onRetry={retry}
        />
      ) : (
        <>
          <div className="mb-5 flex flex-wrap items-center justify-between gap-4">
            <div className="flex min-w-0 flex-wrap items-center gap-3">
              <h1 className="text-[36px] leading-tight font-semibold tracking-[-0.055em] wrap-anywhere">
                {state.data.version}
              </h1>
              <ListingStatus listed={state.data.isListed} />
            </div>
            {isAdmin && (
              <Button
                variant="outline"
                disabled={busy}
                onClick={() => changeListing(!state.data.isListed)}
              >
                {busy
                  ? "Saving…"
                  : state.data.isListed
                    ? "Unlist version"
                    : "List version"}
              </Button>
            )}
          </div>
          {error && (
            <p role="alert" className="mb-4 text-sm text-destructive">
              {error}
            </p>
          )}
          <section
            aria-labelledby="details-heading"
            className="rounded-none border border-border bg-card p-5 sm:p-6"
          >
            <h2 id="details-heading" className="text-base font-semibold">
              Version details
            </h2>
            {state.data.description && (
              <p className="mt-2 text-sm wrap-anywhere text-muted-foreground">
                {state.data.description}
              </p>
            )}
            <div className="mt-5 border-t border-border pt-5">
              <VersionMetadata version={state.data} />
            </div>
          </section>
        </>
      )}
    </>
  )
}

function VersionMetadata({
  version,
  authors,
  compact,
}: {
  version: PackageVersionDetails
  authors?: string
  compact?: boolean
}) {
  return (
    <dl
      className={`grid gap-x-5 gap-y-3 text-sm wrap-anywhere ${compact ? "grid-cols-2" : "sm:grid-cols-2 lg:grid-cols-3"}`}
    >
      <Metadata label="Authors" value={authors} wide />
      <Metadata
        label="Published"
        value={formatPublishedDate(version.publishedAtUtc)}
      />
      <Metadata
        label="Downloads"
        value={
          version.downloadCount == null
            ? undefined
            : numberFormat.format(version.downloadCount)
        }
      />
      <Metadata
        label="Package size"
        value={
          typeof version.packageSizeBytes === "number"
            ? `${numberFormat.format(version.packageSizeBytes)} B`
            : undefined
        }
      />
      <Metadata
        label="Normalized version"
        value={
          version.normalizedVersion !== version.version
            ? version.normalizedVersion
            : undefined
        }
      />
      <Metadata
        label="Release type"
        value={
          typeof version.isPrerelease === "boolean"
            ? version.isPrerelease
              ? "Prerelease"
              : "Stable"
            : undefined
        }
      />
      <Metadata
        label="Package types"
        value={version.packageTypes?.join(", ")}
      />
      <Metadata label="Tags" value={version.tags} wide />
      <Metadata label="Project URL" value={version.projectUrl} wide />
    </dl>
  )
}

function Metadata({
  label,
  value,
  wide,
}: {
  label: string
  value?: string | null
  wide?: boolean
}) {
  if (!value) return null
  return (
    <div className={wide ? "col-span-full" : undefined}>
      <dt className="text-xs font-medium text-muted-foreground">{label}</dt>
      <dd className="mt-0.5">{value}</dd>
    </div>
  )
}
