import { Button } from "@/components/ui/button"

export function RegistryNotice({
  status,
  item,
  emptyMessage,
  onRetry,
}: {
  status: "loading" | "error" | "missing" | "empty"
  item: string
  emptyMessage?: string
  onRetry: () => void
}) {
  return (
    <div className="flex items-center gap-3 rounded-xl border border-[#e5e0d6] bg-[#fffefa] px-5 py-4 text-sm text-[#62655d]">
      {status === "loading" && <p role="status">Loading {item}…</p>}
      {status === "missing" && <p role="alert">Could not find {item}.</p>}
      {status === "empty" && <p>{emptyMessage}</p>}
      {status === "error" && (
        <>
          <p role="alert" className="text-red-700">
            Could not load {item}.
          </p>
          <Button variant="outline" size="sm" onClick={onRetry}>
            Retry
          </Button>
        </>
      )}
    </div>
  )
}
