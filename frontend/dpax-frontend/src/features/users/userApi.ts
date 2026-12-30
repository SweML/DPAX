import {
  identityError,
  postIdentity,
  type Credentials,
} from "@/features/auth/identityApi"

export type UserSummary = {
  id: string
  email: string | null
  userName: string | null
  roles: string[]
  isDisabled: boolean
  createdAtUtc: string | null
  lastLoginAtUtc: string | null
}
export async function getUsers(
  signal: AbortSignal
): Promise<UserSummary[] | null> {
  const response = await fetch("/api/users", { signal })
  if (response.status === 401) return null
  if (!response.ok) throw new Error("Could not load users.")
  return response.json()
}
export async function createUser(credentials: Credentials) {
  const response = await postIdentity("register", credentials)
  if (response.status === 401) return false
  if (response.status === 403)
    throw new Error("Only administrators can create users.")
  if (!response.ok)
    throw await identityError(
      response,
      "Could not create user. Please try again."
    )
  return true
}

export type AccountAction =
  "promote" | "demote" | "disable" | "enable" | "reset" | "delete"
export async function manageUser(
  id: string,
  action: AccountAction,
  password: string
) {
  const path = "/api/users/" + encodeURIComponent(id)
  const body =
    action === "reset"
      ? { password }
      : action === "delete"
        ? undefined
        : action === "promote" || action === "demote"
          ? { isAdmin: action === "promote" }
          : { isDisabled: action === "disable" }
  const response = await fetch(action === "reset" ? path + "/password" : path, {
    method:
      action === "delete" ? "DELETE" : action === "reset" ? "POST" : "PATCH",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  })
  if (response.status === 401) return false
  if (!response.ok)
    throw await identityError(
      response,
      "Could not update this account. Refresh and try again."
    )
  return true
}
