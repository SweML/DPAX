import { ManageUser } from "./ManageUser"
import { useState, type FormEvent } from "react"
import { Dialog } from "@base-ui/react/dialog"
import {
  ArrowUp,
  ArrowDown,
  ChevronsUpDown,
  Plus,
  Search,
  X,
} from "lucide-react"
import { Button } from "@/components/ui/button"
import {
  createUser,
  getUsers,
  type UserSummary,
} from "@/features/auth/identityApi"
import { useRegistryData } from "@/features/package-registry/useRegistryData"
import { RegistryNotice } from "@/features/package-registry/RegistryNotice"
import { useRegistrySort } from "@/features/package-registry/useRegistrySort"

const columns = [
  { key: "userName", label: "Username" },
  { key: "email", label: "Email" },
  { key: "role", label: "Role" },
] as const
const collator = new Intl.Collator(undefined, {
  sensitivity: "base",
  numeric: true,
})
function roles(user: UserSummary) {
  return user.roles.length ? user.roles : ["User"]
}

export function UsersPage({
  currentId,
  onSessionExpired,
}: {
  currentId: string | null
  onSessionExpired: () => void
}) {
  const { state, retry } = useRegistryData(getUsers, onSessionExpired)
  const [query, setQuery] = useState("")
  const [role, setRole] = useState("")
  const [created, setCreated] = useState("")
  const { sort, select } =
    useRegistrySort<(typeof columns)[number]["key"]>("userName")
  const users = state.status === "ready" ? state.data : []
  const search = query.trim().toLowerCase()
  const value = (u: UserSummary) =>
    sort.column === "role" ? roles(u).join(", ") : (u[sort.column] ?? "")
  const matches = users
    .filter(
      (u) =>
        (!role || roles(u).includes(role)) &&
        [u.userName, u.email, ...roles(u)].some((field) =>
          field?.toLowerCase().includes(search)
        )
    )
    .sort(
      (a, b) =>
        collator.compare(value(a), value(b)) *
        (sort.direction === "ascending" ? 1 : -1)
    )
  function clearFilters() {
    setQuery("")
    setRole("")
  }
  return (
    <>
      <div className="mb-6 flex items-center gap-3">
        <h1 className="text-[35px] font-bold tracking-[-0.055em]">Users</h1>
        {state.status === "ready" && (
          <span className="bg-muted px-2 py-1">{matches.length}</span>
        )}
        <div className="ml-auto">
          <CreateUser
            onSessionExpired={onSessionExpired}
            onCreated={(email) => {
              clearFilters()
              setCreated(email)
              retry()
            }}
          />
        </div>
      </div>
      <div className="mb-6 flex flex-wrap gap-2">
        <label className="flex h-10 w-full items-center gap-2 border bg-card px-3 sm:w-76">
          <Search size={16} />
          <input
            aria-label="Search users"
            type="search"
            placeholder="Search users…"
            className="min-w-0 flex-1"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
          />
        </label>
        <select
          aria-label="Filter by role"
          className="h-10 border bg-card px-3"
          value={role}
          onChange={(e) => setRole(e.target.value)}
        >
          <option value="">All roles</option>
          {Array.from(new Set(["Admin", "User", ...users.flatMap(roles)])).map(
            (name) => (
              <option key={name}>{name}</option>
            )
          )}
        </select>
        {(query || role) && (
          <button onClick={clearFilters} className="px-2 underline">
            Clear filters
          </button>
        )}
      </div>
      {created && (
        <p role="status" className="mb-4 wrap-anywhere">
          Created {created}.
        </p>
      )}
      {state.status !== "ready" ? (
        <RegistryNotice item="users" status={state.status} onRetry={retry} />
      ) : matches.length ? (
        <div className="overflow-auto border">
          <table className="w-full min-w-[42rem] table-fixed text-left">
            <thead className="bg-muted text-xs">
              <tr>
                {columns.map(({ key, label }) => {
                  const active = sort.column === key
                  const Icon = !active
                    ? ChevronsUpDown
                    : sort.direction === "ascending"
                      ? ArrowUp
                      : ArrowDown
                  return (
                    <th
                      key={key}
                      scope="col"
                      aria-sort={active ? sort.direction : undefined}
                      className={key === "role" ? "w-28" : ""}
                    >
                      <button
                        className="flex w-full items-center gap-2 px-4 py-3"
                        onClick={() => select(key)}
                      >
                        {label}
                        <Icon size={14} />
                      </button>
                    </th>
                  )
                })}
                <th scope="col" className="w-28">
                  Status
                </th>
                <th scope="col" className="w-24">
                  <span className="sr-only">Actions</span>
                </th>
              </tr>
            </thead>
            <tbody className="bg-card">
              {matches.map((user) => (
                <tr
                  key={user.id}
                  className="border-t wrap-anywhere hover:bg-muted"
                >
                  <th scope="row" className="px-4 py-4 font-medium">
                    {user.userName || "—"}
                    {user.id === currentId && (
                      <span className="text-muted-foreground"> (You)</span>
                    )}
                  </th>
                  <td className="px-4 text-muted-foreground">
                    {user.email || "—"}
                  </td>
                  <td className="px-4">{roles(user).join(", ")}</td>
                  <td className={user.isDisabled ? "text-destructive" : ""}>
                    {user.isDisabled ? "Disabled" : "Active"}
                  </td>
                  <td>
                    <ManageUser
                      user={user}
                      self={user.id === currentId}
                      onSessionExpired={onSessionExpired}
                      onChanged={() => {
                        setCreated("")
                        retry()
                      }}
                    />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : (
        <p role="status">No users match your filters.</p>
      )}
    </>
  )
}

function CreateUser({
  onCreated,
  onSessionExpired,
}: {
  onCreated: (email: string) => void
  onSessionExpired: () => void
}) {
  const [open, setOpen] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState("")
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const data = new FormData(event.currentTarget)
    const email = String(data.get("email")).trim()
    const password = String(data.get("password"))
    if (password !== data.get("confirm")) {
      setError("Passwords do not match.")
      return
    }
    setBusy(true)
    setError("")
    try {
      if (!(await createUser({ email, password }))) {
        onSessionExpired()
        return
      }
      setOpen(false)
      onCreated(email)
    } catch (err) {
      setError(err instanceof Error ? err.message : "Could not create user.")
    } finally {
      setBusy(false)
    }
  }
  return (
    <Dialog.Root
      open={open}
      onOpenChange={(next) => {
        if (!busy) {
          setError("")
          setOpen(next)
        }
      }}
    >
      <Dialog.Trigger render={<Button />}>
        <Plus />
        Create user
      </Dialog.Trigger>
      <Dialog.Portal>
        <Dialog.Backdrop className="fixed inset-0 z-40 bg-black/50" />
        <Dialog.Popup className="fixed top-1/2 left-1/2 z-50 max-h-[92dvh] w-[min(26rem,92vw)] -translate-x-1/2 -translate-y-1/2 overflow-auto border bg-card p-6 text-card-foreground shadow-xl">
          <div className="flex items-center justify-between">
            <Dialog.Title className="text-xl font-semibold">
              Create user
            </Dialog.Title>
            <Dialog.Close
              disabled={busy}
              className="cursor-pointer p-2 hover:bg-muted"
              aria-label="Close"
            >
              <X size={18} />
            </Dialog.Close>
          </div>
          <Dialog.Description className="mt-1 text-sm text-muted-foreground">
            The email becomes the username. New users have no admin access.
          </Dialog.Description>
          <form
            onSubmit={submit}
            className="mt-5 space-y-4 text-sm"
            aria-busy={busy}
          >
            {[
              ["email", "Email"],
              ["password", "Password"],
              ["confirm", "Confirm password"],
            ].map(([name, label]) => (
              <label key={name} className="block font-medium">
                {label}
                <input
                  required
                  disabled={busy}
                  type={name === "email" ? "email" : "password"}
                  autoComplete={name === "email" ? "off" : "new-password"}
                  name={name}
                  className="mt-1.5 h-10 w-full border bg-background px-3 font-normal"
                />
              </label>
            ))}
            {error && (
              <p role="alert" className="wrap-anywhere text-destructive">
                {error}
              </p>
            )}
            <div className="flex justify-end gap-2 pt-2">
              <Dialog.Close
                disabled={busy}
                className="cursor-pointer px-3 hover:bg-muted"
              >
                Cancel
              </Dialog.Close>
              <Button type="submit" className="rounded-none" disabled={busy}>
                {busy ? "Creating…" : "Create user"}
              </Button>
            </div>
          </form>
        </Dialog.Popup>
      </Dialog.Portal>
    </Dialog.Root>
  )
}
