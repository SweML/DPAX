import { useEffect } from "react"
import { SignInPage } from "@/features/auth/SignInPage"
import { useAuthSession } from "@/features/auth/useAuthSession"
import { PackagesPage } from "@/features/package-registry/PackagesPage"

export default function App() {
  const { user, loading, signIn, signOut, clearSession } = useAuthSession()
  const route = window.location.pathname.match(
    /^\/packages(?:\/([^/]+)(?:\/versions\/([^/]+))?)?\/?$/
  )
  const isPackagesRoute = route !== null

  useEffect(() => {
    if (loading) return

    if (user && isPackagesRoute) return
    const path = user ? "/packages" : "/"
    if (window.location.pathname !== path) {
      window.history.replaceState(null, "", path)
    }
  }, [isPackagesRoute, loading, user])

  if (loading) {
    return (
      <main className="grid min-h-screen place-items-center bg-[#f7f6f2] text-sm text-[#62655d]">
        <p role="status">Checking your session…</p>
      </main>
    )
  }

  return (
    <div className="min-h-screen bg-[#f7f6f2] text-[#20231f]">
      {user ? (
        <PackagesPage
          user={user}
          packageId={route?.[1]}
          versionId={route?.[2]}
          onSignOut={signOut}
          onSessionExpired={clearSession}
        />
      ) : (
        <SignInPage onSignIn={signIn} />
      )}
    </div>
  )
}
