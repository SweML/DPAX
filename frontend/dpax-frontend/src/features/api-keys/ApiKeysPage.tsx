import { useEffect, useState, type FormEvent } from "react"
import { Dialog } from "@base-ui/react/dialog"
import { Copy, Plus, X } from "lucide-react"
import { Button } from "@/components/ui/button"
import { useRegistryData } from "@/features/package-registry/useRegistryData"
import { RegistryNotice } from "@/features/package-registry/RegistryNotice"
import { createKey, listKeys, revokeKey, type FeedKey } from "./keyApi"

export function ApiKeysPage({
  onSessionExpired,
}: {
  onSessionExpired: () => void
}) {
  const { state, retry } = useRegistryData(listKeys, onSessionExpired)
  const [now, setNow] = useState(Date.now)
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 30000)
    return () => window.clearInterval(timer)
  }, [])
  const [target, setTarget] = useState<FeedKey>()
  const [secret, setSecret] = useState("")
  const [open, setOpen] = useState(false)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState("")
  function show(key?: FeedKey) {
    setTarget(key)
    setMessage("")
    setOpen(true)
  }
  function close() {
    if (busy) return
    setOpen(false)
    setSecret("")
    setMessage("")
  }
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    const data = new FormData(event.currentTarget)
    setBusy(true)
    setMessage("")
    try {
      if (target) {
        if (!(await revokeKey(target.id))) {
          onSessionExpired()
          return
        }
        setOpen(false)
      } else {
        const token = await createKey(
          String(data.get("name")).trim(),
          data.get("access") === "write",
          Number(data.get("days"))
        )
        if (!token) {
          onSessionExpired()
          return
        }
        setSecret(token)
      }
      retry()
    } catch (e) {
      setMessage(e instanceof Error ? e.message : "Request failed.")
    } finally {
      setBusy(false)
    }
  }
  async function copy() {
    try {
      await navigator.clipboard.writeText(secret)
      setMessage("Copied.")
    } catch {
      setMessage("Select the key and copy it manually.")
    }
  }
  return (
    <>
      <div className="mb-6 flex items-center justify-between gap-2">
        <h1 className="text-[35px] font-bold tracking-[-0.055em]">API keys</h1>
        <Button onClick={() => show()}>
          <Plus />
          Create key
        </Button>
      </div>
      {state.status !== "ready" ? (
        <RegistryNotice item="API keys" status={state.status} onRetry={retry} />
      ) : state.data.length === 0 ? (
        <p className="border bg-card p-6 text-muted-foreground">
          No API keys yet. Create a key to give a person or build agent access
          to the NuGet feed.
        </p>
      ) : (
        <div className="overflow-auto border">
          <table className="w-full min-w-[42rem] text-left">
            <thead className="bg-muted text-xs">
              <tr>
                {["Name", "Access", "Created", "Expires", "Actions"].map(
                  (label) => (
                    <th key={label} className="px-4 py-3">
                      {label}
                    </th>
                  )
                )}
              </tr>
            </thead>
            <tbody className="bg-card">
              {state.data.map((key) => (
                <tr key={key.id} className="border-t hover:bg-muted">
                  <th
                    scope="row"
                    className="max-w-60 px-4 py-4 font-medium wrap-anywhere"
                  >
                    {key.name}
                  </th>
                  <td className="px-4">
                    {key.canWrite ? "Read / write" : "Read only"}
                  </td>
                  <td className="px-4 text-muted-foreground">
                    {new Date(key.createdAtUtc).toLocaleDateString()}
                  </td>
                  <td className="px-4">
                    {Date.parse(key.expiresAtUtc) <= now
                      ? "Expired"
                      : new Date(key.expiresAtUtc).toLocaleString()}
                  </td>
                  <td className="px-4">
                    <button
                      className="underline underline-offset-4"
                      onClick={() => show(key)}
                    >
                      Revoke
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <Dialog.Root
        open={open}
        onOpenChange={(next) => {
          if (!next) close()
        }}
      >
        <Dialog.Portal>
          <Dialog.Backdrop className="fixed inset-0 z-40 bg-black/50" />
          <Dialog.Popup className="fixed top-1/2 left-1/2 z-50 max-h-[92dvh] w-[min(28rem,92vw)] -translate-x-1/2 -translate-y-1/2 overflow-auto border bg-card p-6 text-sm text-card-foreground shadow-xl">
            <div className="mb-3 flex items-center justify-between">
              <Dialog.Title className="text-xl font-semibold">
                {secret
                  ? "Save your API key"
                  : target
                    ? "Revoke API key"
                    : "Create API key"}
              </Dialog.Title>
              <Dialog.Close
                disabled={busy}
                className="cursor-pointer p-2 hover:bg-muted"
                aria-label="Close"
              >
                <X size={18} />
              </Dialog.Close>
            </div>
            {secret ? (
              <>
                <Dialog.Description>
                  Copy this secret now. You cannot retrieve it after closing
                  this window.
                </Dialog.Description>
                <code className="my-4 block bg-background p-4 wrap-anywhere select-all">
                  {secret}
                </code>
                <div className="flex justify-end gap-2">
                  <Button
                    className="rounded-none"
                    variant="outline"
                    onClick={copy}
                  >
                    <Copy />
                    Copy key
                  </Button>
                  <Button className="rounded-none" onClick={close}>
                    Done
                  </Button>
                </div>
              </>
            ) : (
              <form onSubmit={submit} className="space-y-4">
                {target ? (
                  <Dialog.Description className="wrap-anywhere">
                    Revoke <strong>{target.name}</strong>? Clients using this
                    key will lose access immediately.
                  </Dialog.Description>
                ) : (
                  <>
                    <Dialog.Description className="text-muted-foreground">
                      This key grants NuGet feed access only.
                    </Dialog.Description>
                    <label className="block">
                      Name
                      <input
                        name="name"
                        required
                        maxLength={100}
                        pattern=".*\S.*"
                        placeholder="Build agent"
                        className="mt-1 h-10 w-full border bg-background px-3"
                      />
                    </label>
                    <label className="block">
                      Access
                      <select
                        name="access"
                        className="mt-1 h-10 w-full border bg-background px-3"
                      >
                        <option value="read">Read only</option>
                        <option value="write">Read / write</option>
                      </select>
                    </label>
                    <label className="block">
                      Lifetime in days
                      <input
                        type="number"
                        min={1}
                        max={365}
                        defaultValue={30}
                        name="days"
                        required
                        className="mt-1 h-10 w-full border bg-background px-3"
                      />
                    </label>
                  </>
                )}
                <div className="flex justify-end gap-2">
                  <Dialog.Close disabled={busy} className="cursor-pointer px-3">
                    Cancel
                  </Dialog.Close>
                  <Button
                    type="submit"
                    className="rounded-none"
                    variant={target ? "destructive" : "default"}
                    disabled={busy}
                  >
                    {busy ? "Saving…" : target ? "Revoke key" : "Create key"}
                  </Button>
                </div>
              </form>
            )}
            {message && (
              <p role="status" className="mt-3">
                {message}
              </p>
            )}
          </Dialog.Popup>
        </Dialog.Portal>
      </Dialog.Root>
    </>
  )
}
