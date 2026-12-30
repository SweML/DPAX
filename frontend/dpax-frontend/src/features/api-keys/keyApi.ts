export type FeedKey = {
  id: string
  name: string
  canWrite: boolean
  createdAtUtc: string
  expiresAtUtc: string
}
const path = "/api/api-keys"
export async function listKeys(signal: AbortSignal): Promise<FeedKey[] | null> {
  const response = await fetch(path, { signal })
  if (response.status === 401) return null
  if (!response.ok) throw new Error("Could not load API keys.")
  return response.json()
}
export async function createKey(
  name: string,
  canWrite: boolean,
  ttlDays: number
): Promise<string | null> {
  const response = await fetch(path, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ name, canWrite, ttlDays }),
    cache: "no-store",
  })
  if (response.status === 401) return null
  if (!response.ok)
    throw new Error(
      "Could not create key. Check your permissions and try again."
    )
  return (await response.json()).secret
}
export async function revokeKey(id: string) {
  const response = await fetch(path + "/" + encodeURIComponent(id), {
    method: "DELETE",
  })
  if (response.status === 401) return false
  if (!response.ok && response.status !== 404)
    throw new Error("Could not revoke key.")
  return true
}
