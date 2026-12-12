import { useState, type FormEvent } from "react"
import { Box, X } from "lucide-react"
import { Button } from "@/components/ui/button"
import type { Credentials } from "./identityApi"

export type AuthMode = "login" | "register"

type AuthDialogProps = {
  mode: AuthMode
  onModeChange: (mode: AuthMode) => void
  onClose: () => void
  onSubmit: (credentials: Credentials) => Promise<void>
  onSuccess: () => void
}

export function AuthDialog({
  mode: authMode,
  onModeChange,
  onClose,
  onSubmit,
  onSuccess,
}: AuthDialogProps) {
  const [email, setEmail] = useState("")
  const [password, setPassword] = useState("")
  const [authError, setAuthError] = useState("")
  const [authBusy, setAuthBusy] = useState(false)

  async function submitAuth(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (authBusy) return

    setAuthBusy(true)
    setAuthError("")
    try {
      await onSubmit({ email, password })
      onSuccess()
    } catch (error) {
      setAuthError(
        error instanceof Error ? error.message : "Something went wrong."
      )
    } finally {
      setAuthBusy(false)
    }
  }

  return (
    <div
      className="fixed inset-0 z-50 grid place-items-center bg-[#20231f]/35 p-4"
      onMouseDown={(event) => {
        if (!authBusy && event.target === event.currentTarget) onClose()
      }}
    >
      <form
        onSubmit={submitAuth}
        className="relative w-full max-w-[390px] rounded-[26px] border border-[#e7e4dc] bg-[#fffefa] p-7 shadow-2xl"
      >
        <button
          type="button"
          aria-label="Close"
          onClick={onClose}
          disabled={authBusy}
          className="absolute top-5 right-5 rounded-full p-2 text-[#85877f] hover:bg-[#f1f0eb]"
        >
          <X size={16} />
        </button>
        <span className="grid size-10 place-items-center rounded-xl bg-[#20231f] text-[#f5b88e]">
          <Box size={20} />
        </span>
        <h2 className="mt-5 text-2xl font-semibold tracking-[-.05em]">
          {authMode === "register" ? "Create your account" : "Welcome back"}
        </h2>
        <p className="mt-1 text-sm text-[#85877f]">
          {authMode === "register"
            ? "A home for the packages you publish."
            : "Sign in to your Dpax account."}
        </p>
        <label className="mt-6 block text-xs font-medium text-[#555750]">
          Email
          <input
            required
            type="email"
            autoComplete="email"
            value={email}
            onChange={(event) => setEmail(event.target.value)}
            className="mt-1.5 h-11 w-full rounded-xl border border-[#e5e2dc] bg-white px-3 text-sm outline-none focus:border-[#d98962]"
          />
        </label>
        <label className="mt-4 block text-xs font-medium text-[#555750]">
          Password
          <input
            required
            type="password"
            autoComplete={
              authMode === "register" ? "new-password" : "current-password"
            }
            minLength={authMode === "register" ? 6 : undefined}
            value={password}
            onChange={(event) => setPassword(event.target.value)}
            className="mt-1.5 h-11 w-full rounded-xl border border-[#e5e2dc] bg-white px-3 text-sm outline-none focus:border-[#d98962]"
          />
        </label>
        {authError && (
          <p role="alert" className="mt-3 text-xs text-red-700">
            {authError}
          </p>
        )}
        <Button
          type="submit"
          disabled={authBusy}
          className="mt-5 h-11 w-full rounded-full bg-[#df8154] text-white hover:bg-[#ca7045]"
        >
          {authBusy
            ? "Please wait…"
            : authMode === "register"
              ? "Create account"
              : "Sign in"}
        </Button>
        <p className="mt-4 text-center text-xs text-[#85877f]">
          {authMode === "register"
            ? "Already have an account?"
            : "New to Dpax?"}{" "}
          <button
            type="button"
            onClick={() => {
              setAuthError("")
              onModeChange(authMode === "register" ? "login" : "register")
            }}
            disabled={authBusy}
            className="font-semibold text-[#b96842]"
          >
            {authMode === "register" ? "Sign in" : "Create one"}
          </button>
        </p>
      </form>
    </div>
  )
}
