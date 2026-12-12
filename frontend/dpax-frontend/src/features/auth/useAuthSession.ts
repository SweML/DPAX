import { useEffect, useState } from "react"
import * as identity from "./identityApi"
import type { Credentials, SessionUser } from "./identityApi"

export function useAuthSession() {
  const [user, setUser] = useState<SessionUser | null>(null)
  const [loading, setLoading] = useState(true)

  useEffect(() => {
    const request = new AbortController()

    async function restoreSession() {
      try {
        const currentUser = await identity.getCurrentUser(request.signal)
        if (!request.signal.aborted) setUser(currentUser)
      } catch {
        if (!request.signal.aborted) setUser(null)
      } finally {
        if (!request.signal.aborted) setLoading(false)
      }
    }

    void restoreSession()
    return () => request.abort()
  }, [])

  async function signIn(credentials: Credentials) {
    await identity.signIn(credentials)
    const currentUser = await identity.getCurrentUser()
    if (!currentUser)
      throw new Error(
        "Could not start your session. Please try signing in again."
      )
    setUser(currentUser)
  }

  async function register(credentials: Credentials) {
    await identity.register(credentials)
    try {
      await signIn(credentials)
    } catch {
      throw new Error("Account created. Sign in to continue.")
    }
  }

  async function signOut() {
    await identity.signOut()
    setUser(null)
  }

  return { user, loading, signIn, register, signOut }
}
