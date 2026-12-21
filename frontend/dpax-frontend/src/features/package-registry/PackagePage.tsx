import { useCallback, useState } from "react"
import { ArrowLeft, ArrowUpRight } from "lucide-react"
import { Button } from "@/components/ui/button"
import { RegistryNotice } from "./RegistryNotice"
import { PublishedDate, SortableHeader } from "./RegistryTable"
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
  type PackageVersionDetails,
} from "./registryApi"
import { useRegistryData } from "./useRegistryData"
import { useRegistrySort } from "./useRegistrySort"

type PackagePageProps = {
  packageId: string
  versionId?: string
  isAdmin: boolean
  onSessionExpired: () => void
}

const numberFormat = new Intl.NumberFormat()
const versionColumns = [
  { key: "version", label: "Version" },
  { key: "status", label: "Status" },
  { key: "published", label: "Published" },
  { key: "downloads", label: "Downloads" },
] as const

function ListingStatus({ listed }: { listed: boolean }) {
  return (
    <span
      className={
        listed
          ? "rounded-md bg-[#e8efe2] px-2 py-1 text-xs font-medium text-[#395638]"
          : "rounded-md bg-[#f3e8da] px-2 py-1 text-xs font-medium text-[#75512e]"
      }
    >
      {listed ? "Listed" : "Unlisted"}
    </span>
  )
}

export function PackagePage({
  packageId,
  versionId,
  isAdmin,
  onSessionExpired,
}: PackagePageProps) {
  const packagePath = `/packages/${encodeURIComponent(packageId)}`

  return (
    <>
      <a
        href="/packages"
        className="mb-5 inline-flex items-center gap-2 text-sm font-medium text-[#74533f] hover:underline"
      >
        <ArrowLeft size={16} aria-hidden="true" /> Packages
      </a>
      {versionId ? (
        <VersionPage
          packageId={packageId}
          versionId={versionId}
          packagePath={packagePath}
          isAdmin={isAdmin}
          onSessionExpired={onSessionExpired}
        />
      ) : (
        <PackageHistory
          packageId={packageId}
          packagePath={packagePath}
          onSessionExpired={onSessionExpired}
        />
      )}
    </>
  )
}

type PackageHistoryProps = {
  packageId: string
  packagePath: string
  onSessionExpired: () => void
}

function PackageHistory({
  packageId,
  packagePath,
  onSessionExpired,
}: PackageHistoryProps) {
  const loadPackage = useCallback(
    (signal: AbortSignal) => getPackage(packageId, signal),
    [packageId]
  )
  const { state, retry } = useRegistryData(loadPackage, onSessionExpired)
  const [listing, setListing] = useState("all")

  if (state.status !== "ready")
    return (
      <RegistryNotice
        status={state.status}
        item="the package"
        onRetry={retry}
      />
    )

  return (
    <>
      <h1 className="mb-6 text-[36px] leading-tight font-semibold tracking-[-0.055em] wrap-anywhere">
        {state.data.name}
      </h1>
      <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
        <h2
          id="versions-heading"
          className="text-sm font-semibold text-[#62655d]"
        >
          Versions
        </h2>
        <select
          aria-label="Version listing status"
          value={listing}
          onChange={(event) => setListing(event.target.value)}
          className="h-9 rounded-md border border-[#dfd9cf] bg-[#fffefa] px-2 text-sm text-[#4f5149] focus-visible:outline-2 focus-visible:outline-[#b95a31]"
        >
          <option value="all">Any listing status</option>
          <option value="listed">Listed</option>
          <option value="unlisted">Unlisted</option>
        </select>
      </div>
      <div className="grid gap-6 lg:grid-cols-[minmax(0,1fr)_19rem] lg:gap-x-5">
        <VersionList
          packageId={packageId}
          packagePath={packagePath}
          listing={listing}
          onSessionExpired={onSessionExpired}
        />
        <LatestRelease version={state.data.version} packagePath={packagePath} />
      </div>
    </>
  )
}

function LatestRelease({
  version,
  packagePath,
}: {
  version: PackageDetails["version"]
  packagePath: string
}) {
  return (
    <aside
      aria-labelledby="latest-release-heading"
      className="min-w-0 lg:border-l lg:border-[#e5e0d6] lg:pl-5"
    >
      <div className="flex h-[34px] items-center border-y border-[#e5e0d6] lg:border-t-transparent">
        <h2
          id="latest-release-heading"
          className="text-xs font-semibold text-[#4f5149]"
        >
          Latest listed version
        </h2>
      </div>
      {version ? (
        <div className="pt-4">
          {version.id ? (
            <a
              href={`${packagePath}/versions/${encodeURIComponent(version.id)}`}
              className="mb-2 inline-flex max-w-full items-center gap-1.5 text-sm wrap-anywhere text-[#87401f] hover:underline"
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
            <p className="mt-1 mb-4 text-sm leading-relaxed wrap-anywhere text-[#55574f]">
              {version.description}
            </p>
          )}
          <VersionMetadata
            version={version}
            authors={version.authors}
            compact
          />
        </div>
      ) : (
        <p className="pt-4 text-sm text-[#62655d]">
          No versions are currently listed.
        </p>
      )}
    </aside>
  )
}

function VersionList({
  packageId,
  packagePath,
  listing,
  onSessionExpired,
}: PackageHistoryProps & { listing: string }) {
  const load = useCallback(
    (signal: AbortSignal) => getVersions(packageId, signal),
    [packageId]
  )
  const { state, retry } = useRegistryData(load, onSessionExpired)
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
    <section aria-labelledby="versions-heading" className="min-w-0">
      {state.status === "ready" && versions.length > 0 ? (
        <div className="overflow-x-auto rounded-lg border border-[#e5e0d6] bg-[#fffefa]">
          <table className="w-full min-w-[28rem] table-fixed text-sm">
            <colgroup>
              <col />
              <col className="w-26" />
              <col className="w-29" />
              <col className="w-26" />
            </colgroup>
            <thead className="border-b border-[#e5e0d6] bg-[#f0ebe2]">
              <tr>
                {versionColumns.map((column) => (
                  <SortableHeader
                    key={column.key}
                    label={column.label}
                    direction={
                      sort.column === column.key ? sort.direction : undefined
                    }
                    onSort={() =>
                      select(
                        column.key,
                        column.key === "status" ? "ascending" : "descending"
                      )
                    }
                  />
                ))}
              </tr>
            </thead>
            <tbody className="divide-y divide-[#eee8de]">
              {versions.map((version) => (
                <tr key={version.id} className="hover:bg-[#fcf7ee]">
                  <th scope="row" className="p-0 text-left">
                    <a
                      href={`${packagePath}/versions/${encodeURIComponent(version.id)}`}
                      className="block px-3 py-2 font-semibold wrap-anywhere text-[#87401f] hover:underline focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-[#b95a31]"
                    >
                      <code className="text-[13px]">{version.version}</code>
                    </a>
                  </th>
                  <td className="px-3 py-1.5">
                    <ListingStatus listed={version.isListed} />
                  </td>
                  <td className="px-3 py-1.5 text-xs whitespace-nowrap text-[#55574f]">
                    <PublishedDate value={version.publishedAtUtc} />
                  </td>
                  <td className="px-3 py-1.5 text-[#55574f] tabular-nums">
                    {version.downloadCount == null
                      ? "—"
                      : numberFormat.format(version.downloadCount)}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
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
    </section>
  )
}

function VersionPage({
  packageId,
  versionId,
  packagePath,
  isAdmin,
  onSessionExpired,
}: PackagePageProps & {
  versionId: string
  packagePath: string
}) {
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
        className="mb-3 block text-sm font-semibold wrap-anywhere text-[#74533f] hover:underline"
      >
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
            <p role="alert" className="mb-4 text-sm text-red-700">
              {error}
            </p>
          )}
          <section
            aria-labelledby="details-heading"
            className="rounded-xl border border-[#e5e0d6] bg-[#fffefa] p-5 sm:p-6"
          >
            <h2 id="details-heading" className="text-base font-semibold">
              Version details
            </h2>
            {state.data.description && (
              <p className="mt-2 text-sm wrap-anywhere text-[#55574f]">
                {state.data.description}
              </p>
            )}
            <div className="mt-5 border-t border-[#ebe4da] pt-5">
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
      <dt className="text-xs font-medium text-[#62655d]">{label}</dt>
      <dd className="mt-0.5">{value}</dd>
    </div>
  )
}
