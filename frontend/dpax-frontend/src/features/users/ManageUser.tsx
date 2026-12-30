import { useState, type FormEvent } from "react"
import { Dialog } from "@base-ui/react/dialog"
import { X } from "lucide-react"
import { Button } from "@/components/ui/button"
import {
  manageUser,
  type AccountAction,
  type UserSummary,
} from "@/features/auth/identityApi"

const actions = {
  promote: [
    "Make admin",
    "This grants access to users, API keys and package administration.",
  ],
  demote: ["Remove admin", "This removes administrator privileges."],
  enable: ["Enable account", "This user will be able to sign in again."],
  disable: [
    "Disable account",
    "This blocks sign-in until an administrator enables the account.",
  ],
  reset: ["Reset password", "The new password takes effect immediately."],
  delete: [
    "Delete account",
    "This permanently removes the account and cannot be undone.",
  ],
}

function date(value: string | null) {
  return value ? new Date(value).toLocaleString() : "Unknown"
}

export function ManageUser({
  user,
  self,
  onChanged,
  onSessionExpired,
}: {
  user: UserSummary
  self: boolean
  onChanged: () => void
  onSessionExpired: () => void
}) {
  const [open, setOpen] = useState(false)
  const [action, setAction] = useState<AccountAction>()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState("")
  const name = user.email || user.userName || user.id
  const available: AccountAction[] = [
    user.roles.includes("Admin") ? "demote" : "promote",
    user.isDisabled ? "enable" : "disable",
    "reset",
    "delete",
  ]
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!action || busy) return
    const data = new FormData(event.currentTarget)
    const password = String(data.get("password") ?? "")
    if (action === "reset" && password !== data.get("confirm")) {
      setError("Passwords do not match.")
      return
    }
    if (action === "delete" && data.get("name") !== name) {
      setError("The account name does not match.")
      return
    }
    setBusy(true)
    try {
      if (!(await manageUser(user.id, action, password))) {
        onSessionExpired()
        return
      }
      setOpen(false)
      onChanged()
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not update user.")
    } finally {
      setBusy(false)
    }
  }
  return (
    <Dialog.Root
      open={open}
      onOpenChange={(next) => {
        if (!busy) {
          setOpen(next)
          setAction(undefined)
          setError("")
        }
      }}
    >
      <Dialog.Trigger
        className="underline underline-offset-4"
        aria-label={(self ? "View " : "Manage ") + name}
      >
        {self ? "View" : "Manage"}
      </Dialog.Trigger>
      <Dialog.Portal>
        <Dialog.Backdrop className="fixed inset-0 z-40 bg-black/50" />
        <Dialog.Popup className="fixed top-1/2 left-1/2 z-50 max-h-[92dvh] w-[min(28rem,92vw)] -translate-x-1/2 -translate-y-1/2 overflow-auto border bg-card p-6 text-sm text-card-foreground shadow-xl">
          <div className="flex items-center justify-between">
            <Dialog.Title className="text-xl font-semibold">
              {action ? actions[action][0] : "Account details"}
            </Dialog.Title>
            <Dialog.Close
              disabled={busy}
              className="cursor-pointer p-2 hover:bg-muted"
              aria-label="Close"
            >
              <X size={18} />
            </Dialog.Close>
          </div>
          <Dialog.Description className="mb-5 font-mono wrap-anywhere text-muted-foreground">
            {name}
          </Dialog.Description>
          {action ? (
            <form key={action} onSubmit={submit} className="space-y-4">
              <p>
                {actions[action][1]}{" "}
                {action !== "enable" && "Existing sessions will end."}
              </p>
              {action === "reset" &&
                ["password", "confirm"].map((field) => (
                  <label className="block" key={field}>
                    {field === "password" ? "New password" : "Confirm password"}
                    <input
                      name={field}
                      required
                      autoComplete="new-password"
                      className="mt-1 h-10 w-full border bg-background px-3"
                      type="password"
                    />
                  </label>
                ))}
              {action === "delete" && (
                <label className="block wrap-anywhere">
                  Type <strong>{name}</strong> to confirm
                  <input
                    name="name"
                    required
                    autoComplete="off"
                    className="mt-1 h-10 w-full border bg-background px-3"
                  />
                </label>
              )}
              {error && (
                <p role="alert" className="text-destructive">
                  {error}
                </p>
              )}
              <div className="flex justify-end gap-2">
                <Button
                  type="button"
                  className="rounded-none"
                  variant="outline"
                  disabled={busy}
                  onClick={() => {
                    setAction(undefined)
                    setError("")
                  }}
                >
                  Cancel
                </Button>
                <Button
                  className="rounded-none"
                  variant={action === "delete" ? "destructive" : "default"}
                  type="submit"
                  disabled={busy}
                >
                  {busy ? "Saving…" : actions[action][0]}
                </Button>
              </div>
            </form>
          ) : (
            <>
              <dl className="grid grid-cols-[auto_1fr] gap-3 border-y py-4">
                <dt>Created</dt>
                <dd className="text-right">{date(user.createdAtUtc)}</dd>
                <dt>Last sign-in</dt>
                <dd className="text-right">{date(user.lastLoginAtUtc)}</dd>
              </dl>
              {self ? (
                <p className="mt-4 text-muted-foreground">
                  Another administrator must manage your account.
                </p>
              ) : (
                <div className="mt-4 grid gap-1">
                  {available.map((a) => (
                    <Button
                      key={a}
                      className="justify-start rounded-none"
                      variant={a === "delete" ? "destructive" : "ghost"}
                      onClick={() => setAction(a)}
                    >
                      {actions[a][0]}
                    </Button>
                  ))}
                </div>
              )}
            </>
          )}
        </Dialog.Popup>
      </Dialog.Portal>
    </Dialog.Root>
  )
}
