export type PackageSummary = {
  id: string
  name: string
  version: {
    version: string
    title: string | null
    authors: string
    publishedAtUtc?: string | null
  } | null
}

export type PackageVersion = {
  id: string
  version: string
  isListed: boolean
  publishedAtUtc?: string | null
  downloadCount?: number | null
}

export type PackageVersionDetails = PackageVersion & {
  packageName: string
  normalizedVersion: string
  description: string
  tags: string | null
  projectUrl: string | null
  packageTypes: string[] | null
  isPrerelease: boolean
  packageSizeBytes: number
}

export type PackageDetails = {
  id: string
  name: string
  version:
    (PackageVersionDetails & { title: string | null; authors: string }) | null
}

export class RegistryNotFoundError extends Error {}

async function getRegistryData<T>(path: string, signal: AbortSignal) {
  const response = await fetch(path, { signal })
  if (response.status === 401) return null
  if (response.status === 404) throw new RegistryNotFoundError()
  if (!response.ok) throw new Error("Could not load registry data.")
  return (await response.json()) as T
}

export function getPackages(signal: AbortSignal) {
  return getRegistryData<PackageSummary[]>("/api/packages", signal)
}

export function getPackage(packageId: string, signal: AbortSignal) {
  return getRegistryData<PackageDetails>(
    `/api/packages/${encodeURIComponent(packageId)}`,
    signal
  )
}

export function getVersions(packageId: string, signal: AbortSignal) {
  return getRegistryData<PackageVersion[]>(
    `/api/packages/${encodeURIComponent(packageId)}/versions`,
    signal
  )
}

function versionUrl(packageId: string, versionId: string) {
  return `/api/packages/${encodeURIComponent(packageId)}/versions/${encodeURIComponent(versionId)}`
}

export function getVersion(
  packageId: string,
  versionId: string,
  signal: AbortSignal
) {
  return getRegistryData<PackageVersionDetails>(
    versionUrl(packageId, versionId),
    signal
  )
}

export async function setVersionListing(
  packageId: string,
  versionId: string,
  isListed: boolean
) {
  const response = await fetch(versionUrl(packageId, versionId), {
    method: "PATCH",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ isListed }),
  })
  if (response.status === 401) return false
  if (response.status === 403)
    throw new Error("An admin account is required to change listing status.")
  if (!response.ok)
    throw new Error("Could not change listing status. Please try again.")
  return true
}
