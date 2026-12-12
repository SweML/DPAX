import { useState } from "react"
import {
  ArrowRight,
  ArrowUpRight,
  Box,
  ChevronDown,
  GitBranch,
  LogOut,
  UserRound,
} from "lucide-react"
import { Button } from "@/components/ui/button"
import { AuthDialog, type AuthMode } from "@/features/auth/AuthDialog"
import { useAuthSession } from "@/features/auth/useAuthSession"

export function SiteHeader() {
  const { user, loading, signIn, register, signOut } = useAuthSession()
  const [profileOpen, setProfileOpen] = useState(false)
  const [authMode, setAuthMode] = useState<AuthMode | null>(null)
  const [signingOut, setSigningOut] = useState(false)
  const [signOutError, setSignOutError] = useState("")
  const displayName = user?.userName || user?.email || "Account"

  async function handleSignOut() {
    setSigningOut(true)
    setSignOutError("")
    try {
      await signOut()
      setProfileOpen(false)
    } catch {
      setSignOutError("Could not sign out. Please try again.")
    } finally {
      setSigningOut(false)
    }
  }

  return (
    <>
      <header className="relative z-20 mx-auto flex h-[76px] max-w-[1320px] items-center justify-between border-b border-[#e7e5df] px-6 lg:px-10">
        <a
          href="#home"
          className="flex items-center gap-2.5"
          aria-label="Dpax home"
        >
          <span className="grid size-9 place-items-center rounded-xl bg-[#20231f] text-[#f5b88e]">
            <Box size={19} strokeWidth={2.2} />
          </span>
          <span className="text-[19px] font-semibold tracking-[-0.06em]">
            dpax<span className="text-[#e98856]">.</span>
          </span>
        </a>
        <nav className="hidden items-center gap-8 text-[13px] font-medium text-[#686a64] md:flex">
          <a className="transition-colors hover:text-[#20231f]" href="#explore">
            Explore
          </a>
          <a
            className="transition-colors hover:text-[#20231f]"
            href="#how-it-works"
          >
            How it works
          </a>
          <a
            className="inline-flex items-center gap-1 transition-colors hover:text-[#20231f]"
            href="#docs"
          >
            Docs <ArrowUpRight size={13} />
          </a>
        </nav>
        <div className="relative flex items-center gap-2.5">
          <Button
            variant="ghost"
            size="sm"
            className="hidden text-[#565952] sm:inline-flex"
          >
            <GitBranch size={15} /> GitHub
          </Button>
          <Button
            onClick={() => setProfileOpen((open) => !open)}
            disabled={loading}
            variant="outline"
            className="h-10 gap-2 rounded-full border-[#e5e2dc] bg-white/70 pr-3 pl-1.5"
          >
            <span className="grid size-7 place-items-center rounded-full bg-[#f4d5c3] text-[11px] font-semibold text-[#71452f]">
              {user ? (
                displayName.slice(0, 2).toUpperCase()
              ) : (
                <UserRound size={14} />
              )}
            </span>
            <span className="hidden text-xs sm:inline">{displayName}</span>
            <ChevronDown size={14} className="text-[#878981]" />
          </Button>
          {profileOpen && (
            <div className="absolute top-12 right-0 w-60 rounded-2xl border border-[#e8e5de] bg-white p-2 shadow-xl shadow-black/8">
              {user ? (
                <>
                  <div className="border-b border-[#efede8] px-3 py-2.5">
                    <p className="text-sm font-semibold">
                      {user.userName || "Your account"}
                    </p>
                    <p className="mt-0.5 text-xs text-[#85877f]">
                      {user.email}
                    </p>
                  </div>
                  <button
                    onClick={handleSignOut}
                    disabled={signingOut}
                    className="flex w-full items-center gap-2 rounded-lg px-3 py-2.5 text-left text-sm text-[#595b54] hover:bg-[#f7f6f2]"
                  >
                    <LogOut size={15} /> Sign out
                  </button>
                  {signOutError && (
                    <p role="alert" className="px-3 py-2 text-xs text-red-700">
                      {signOutError}
                    </p>
                  )}
                </>
              ) : (
                <>
                  <div className="px-3 py-2.5">
                    <p className="text-sm font-semibold">Welcome to Dpax</p>
                    <p className="mt-0.5 text-xs text-[#85877f]">
                      Sign in to manage your packages.
                    </p>
                  </div>
                  <button
                    onClick={() => {
                      setAuthMode("login")
                      setProfileOpen(false)
                    }}
                    className="flex w-full items-center gap-2 rounded-lg px-3 py-2.5 text-left text-sm text-[#595b54] hover:bg-[#f7f6f2]"
                  >
                    Sign in
                  </button>
                  <button
                    onClick={() => {
                      setAuthMode("register")
                      setProfileOpen(false)
                    }}
                    className="flex w-full items-center gap-2 rounded-lg px-3 py-2.5 text-left text-sm text-[#595b54] hover:bg-[#f7f6f2]"
                  >
                    Create account <ArrowRight size={14} />
                  </button>
                </>
              )}
            </div>
          )}
        </div>
      </header>
      {authMode && (
        <AuthDialog
          mode={authMode}
          onModeChange={setAuthMode}
          onClose={() => setAuthMode(null)}
          onSubmit={authMode === "register" ? register : signIn}
          onSuccess={() => {
            setAuthMode(null)
            setProfileOpen(true)
          }}
        />
      )}
    </>
  )
}
