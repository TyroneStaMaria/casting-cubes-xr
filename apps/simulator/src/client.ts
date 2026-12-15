import { Api } from "@casting-cubes/contracts"
import { Effect } from "effect"
import { FetchHttpClient } from "effect/http"
import { HttpApiClient } from "effect/http-api"

export const client = HttpApiClient.make(Api, { baseUrl: new URL("/api", window.location.origin) }).pipe(
  Effect.provide(FetchHttpClient.layer),
  Effect.runSync,
)
