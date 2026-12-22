import { useState, type FormEvent } from "react"
import { ArrowRight } from "lucide-react"
import { DpaxBrand } from "@/components/DpaxBrand"
import { Button } from "@/components/ui/button"
import type { Credentials } from "./identityApi"

export function SignInPage({
  onSignIn,
}: {
  onSignIn: (credentials: Credentials) => Promise<void>
}) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState("")

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const values = new FormData(event.currentTarget)
    setBusy(true)
    setError("")

    try {
      await onSignIn({
        email: String(values.get("email")).trim(),
        password: String(values.get("password")),
      })
    } catch (error) {
      setError(error instanceof Error ? error.message : "Could not sign in.")
    } finally {
      setBusy(false)
    }
  }

  return (
    <main className="grid min-h-screen place-items-center px-5 py-12">
      <section className="w-full max-w-[410px] overflow-hidden rounded-none border border-border bg-card">
        <div className="border-b border-border bg-background px-7 py-5 sm:px-9">
          <DpaxBrand />
        </div>
        <div className="p-7 sm:p-9">
          <h1 className="text-[34px] leading-none font-semibold tracking-[-0.065em]">
            Sign in
          </h1>
          <p className="mt-2 text-sm text-muted-foreground">
            Manage your NuGet feed.
          </p>
          <form onSubmit={submit} className="mt-7 space-y-4" aria-busy={busy}>
            <label className="block text-sm font-medium">
              Email
              <input
                name="email"
                type="email"
                autoComplete="username"
                required
                className="mt-1.5 h-11 w-full rounded-none border border-border bg-background px-3 font-normal focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary"
              />
            </label>
            <label className="block text-sm font-medium">
              Password
              <input
                name="password"
                type="password"
                autoComplete="current-password"
                required
                className="mt-1.5 h-11 w-full rounded-none border border-border bg-background px-3 font-normal focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary"
              />
            </label>
            {error && (
              <p role="alert" className="text-sm text-destructive">
                {error}
              </p>
            )}
            <Button
              type="submit"
              disabled={busy}
              className="mt-1 h-11 w-full justify-between rounded-none px-4"
            >
              {busy ? "Signing in…" : "Sign in"}
              <ArrowRight size={17} aria-hidden="true" />
            </Button>
          </form>
        </div>
      </section>
    </main>
  )
}
