import { createServer } from "node:http"
import { Api, type SimulatorState } from "@casting-cubes/contracts"
import { NodeHttpServer, NodeRuntime } from "@effect/platform-node"
import { Config, Effect, Layer, Ref } from "effect"
import { HttpRouter } from "effect/http"
import { HttpApiBuilder } from "effect/http-api"
import { storyTurn } from "./story.ts"

const system = HttpApiBuilder.group(Api, "system", (handlers) =>
  handlers.handle("health", () => Effect.succeed({ status: "ok" as const })),
)

const simulator = HttpApiBuilder.group(Api, "simulator", (handlers) =>
  Effect.gen(function* () {
    const state = yield* Ref.make<SimulatorState | null>(null)
    return handlers
      .handle("publish", ({ payload }) => Ref.set(state, payload))
      .handle("latest", () => Ref.get(state))
  }),
)

const story = HttpApiBuilder.group(Api, "story", (handlers) =>
  handlers.handle("turn", ({ payload }) => storyTurn(payload)),
)

const httpServer = NodeHttpServer.layerConfig(createServer, {
  host: Config.NonEmptyString("HOST").pipe(Config.withDefault("127.0.0.1")),
  port: Config.Port("PORT").pipe(Config.withDefault(3000)),
})

HttpApiBuilder.layer(Api, { openapiPath: "/openapi.json" }).pipe(
  Layer.provide([system, simulator, story]),
  HttpRouter.serve,
  Layer.provide(httpServer),
  Layer.launch,
  NodeRuntime.runMain,
)
