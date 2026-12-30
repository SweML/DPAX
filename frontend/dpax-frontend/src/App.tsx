import { ApiKeysPage } from "@/features/api-keys/ApiKeysPage"
import { AppShell } from "@/components/AppShell"
import { UsersPage } from "@/features/users/UsersPage"
import { useEffect } from "react"
import { SignInPage } from "@/features/auth/SignInPage"
import { useAuthSession } from "@/features/auth/useAuthSession"
import { PackagesPage } from "@/features/package-registry/PackagesPage"

export default function App() {
  const { user, loading, signIn, signOut, clearSession } = useAuthSession()
  const route = window.location.pathname.match(
    /^\/packages(?:\/([^/]+)(?:\/versions\/([^/]+))?)?\/?$/
  )
  const usersActive = Boolean(
    user?.isAdmin && /^\/users\/?$/.test(window.location.pathname)
  )
  const keysActive = Boolean(
    user?.isAdmin && /^\/api-keys\/?$/.test(window.location.pathname)
  )
  const validRoute = route !== null || usersActive || keysActive

  useEffect(() => {
    if (loading) return

    if (user && validRoute) return
    const path = user ? "/packages" : "/"
    if (window.location.pathname !== path) {
      window.history.replaceState(null, "", path)
    }
  }, [validRoute, loading, user])

  return (
    <div className="min-h-screen bg-background text-foreground">
      {loading ? (
        <main className="grid min-h-screen place-items-center bg-background text-sm text-muted-foreground">
          <p role="status">Checking your session…</p>
        </main>
      ) : user ? (
        <AppShell
          user={user}
          page={keysActive ? "api-keys" : usersActive ? "users" : "packages"}
          onSignOut={signOut}
        >
          {keysActive ? (
            <ApiKeysPage onSessionExpired={clearSession} />
          ) : usersActive ? (
            <UsersPage currentId={user.id} onSessionExpired={clearSession} />
          ) : (
            <PackagesPage
              isAdmin={user.isAdmin}
              packageId={route?.[1]}
              versionId={route?.[2]}
              onSessionExpired={clearSession}
            />
          )}
        </AppShell>
      ) : (
        <SignInPage onSignIn={signIn} />
      )}
    </div>
  )
}
