import { useState, type ReactNode } from "react"
import { KeyRound, Users, Box } from "lucide-react"
import { DpaxBrand } from "@/components/DpaxBrand"
import { AccountMenu } from "@/features/auth/AccountMenu"
import type { SessionUser } from "@/features/auth/identityApi"

export function AppShell({
  user,
  onSignOut,
  page,
  children,
}: {
  user: SessionUser
  onSignOut: () => Promise<void>
  page: "packages" | "users" | "api-keys"
  children: ReactNode
}) {
  const [signingOut, setSigningOut] = useState(false)
  const [signOutError, setSignOutError] = useState(false)

  async function signOut() {
    setSigningOut(true)
    setSignOutError(false)
    try {
      await onSignOut()
    } catch {
      setSignOutError(true)
    } finally {
      setSigningOut(false)
    }
  }

  return (
    <div className="console">
      <header className="flex h-18 items-center gap-3 border-b bg-card px-4 sm:px-7">
        <a className="mr-auto" href="/packages">
          <DpaxBrand />
        </a>
        <AccountMenu user={user} signingOut={signingOut} onSignOut={signOut} />
      </header>
      <div className="grid min-h-[calc(100dvh-4.5rem)] grid-rows-[auto_1fr] lg:grid-cols-[184px_minmax(0,1fr)] lg:grid-rows-1">
        <nav className="registry-nav" aria-label="Main">
          <a
            aria-current={page === "packages" ? "page" : undefined}
            href="/packages"
          >
            <Box />
            Packages
          </a>
          {user.isAdmin && (
            <a
              href="/api-keys"
              aria-current={page === "api-keys" ? "page" : undefined}
            >
              <KeyRound /> API keys
            </a>
          )}
          {user.isAdmin && (
            <a
              href="/users"
              aria-current={page === "users" ? "page" : undefined}
            >
              <Users /> Users
            </a>
          )}
        </nav>
        <main className="mx-auto w-[92%] max-w-[1140px] min-w-0 py-7">
          {signOutError && (
            <p role="alert" className="mb-4 text-destructive">
              Could not sign out. Please try again.
            </p>
          )}
          {children}
        </main>
      </div>
    </div>
  )
}
