import { useEffect, useState } from "react"
import { RegistryNotFoundError } from "./registryApi"

type RegistryState<T> =
  | { status: "loading" }
  | { status: "error" }
  | { status: "missing" }
  | { status: "ready"; data: T }

export function useRegistryData<T>(
  load: (signal: AbortSignal) => Promise<T | null>,
  onSessionExpired: () => void
) {
  const [state, setState] = useState<RegistryState<T>>({ status: "loading" })
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    const request = new AbortController()

    async function fetchData() {
      try {
        const data = await load(request.signal)
        if (request.signal.aborted) return

        if (data === null) onSessionExpired()
        else setState({ status: "ready", data })
      } catch (error) {
        if (!request.signal.aborted) {
          setState({
            status:
              error instanceof RegistryNotFoundError ? "missing" : "error",
          })
        }
      }
    }

    void fetchData()
    return () => request.abort()
  }, [attempt, load, onSessionExpired])

  function retry() {
    setState({ status: "loading" })
    setAttempt((previous) => previous + 1)
  }

  return { state, retry }
}
