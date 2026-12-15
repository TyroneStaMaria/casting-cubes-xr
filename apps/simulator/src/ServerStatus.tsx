import { Api } from "@casting-cubes/contracts"
import { Effect } from "effect"
import { FetchHttpClient } from "effect/http"
import { HttpApiClient } from "effect/http-api"
import { useEffect, useEffectEvent, useState } from "react"
import { snapshot, type Rover } from "./simulation"

const client = HttpApiClient.make(Api, { baseUrl: new URL("/api", window.location.origin) }).pipe(
  Effect.provide(FetchHttpClient.layer),
  Effect.runSync,
)

export function ServerStatus({ rovers }: { rovers: Rover[] }) {
  const [status, setStatus] = useState("Connecting")
  const currentRovers = useEffectEvent(() => rovers)

  useEffect(() => {
    const controller = new AbortController()
    let timer: number
    let sent: Rover[] | undefined
    let refreshAt = 0

    // Sample motion without queuing animation frames. Refresh idle state after a server restart.
    async function sync() {
      const current = currentRovers()
      let delay = 250
      if (current !== sent || Date.now() >= refreshAt) {
        try {
          const request = client.simulator.publish({ payload: snapshot(current) })
          await Effect.runPromise(request.pipe(Effect.timeout("3 seconds")), { signal: controller.signal })
          sent = current
          refreshAt = Date.now() + 10_000
          setStatus("Connected")
        } catch {
          if (controller.signal.aborted) return
          setStatus("Local only")
          delay = 5000
        }
      }
      if (!controller.signal.aborted) timer = window.setTimeout(sync, delay)
    }

    void sync()
    return () => {
      controller.abort()
      clearTimeout(timer)
    }
  }, [])

  return (
    <span className="connection" role="status" data-status={status}>
      {status === "Connected"
        ? <a href="/api/simulator/state" target="_blank" rel="noreferrer" title="View the latest state on the server">Connected</a>
        : status}
    </span>
  )
}
