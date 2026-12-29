import { mkdir, writeFile } from "node:fs/promises"
import { createServer } from "node:http"
import { Api, type SimulatorState, type XrSetup } from "@casting-cubes/contracts"
import { NodeHttpServer, NodeRuntime } from "@effect/platform-node"
import { Config, Effect, Layer, Ref } from "effect"
import { HttpRouter } from "effect/http"
import { HttpApiBuilder } from "effect/http-api"
import { directPigs } from "./pigs.ts"
import { nextBeat, suggestNames } from "./story.ts"
import { checkSetup, prepareXr } from "./xrStory.ts"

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

const logs = new URL("../../../logs/stories/", import.meta.url)
const sharedSetup = Ref.makeUnsafe<XrSetup | null>(null)
const story = HttpApiBuilder.group(Api, "story", (handlers) =>
  handlers
    .handle("next", ({ payload }) => nextBeat(payload))
    .handle("direct", ({ payload }) => directPigs(payload))
    .handle("shareSetup", ({ payload }) => checkSetup(payload).pipe(Effect.andThen(Ref.set(sharedSetup, payload))))
    .handle("loadSetup", () => Ref.get(sharedSetup))
    .handle("prepareXr", ({ payload }) => prepareXr(payload))
    .handle("saveLog", ({ payload }) => Effect.tryPromise({
      try: async () => {
        await mkdir(logs, { recursive: true })
        await writeFile(new URL(payload.filename, logs), payload.markdown, "utf8")
      },
      catch: () => ({ _tag: "StoryError" as const, message: "Couldn’t save the story log. Download a copy instead." }),
    }))
    .handle("names", ({ payload }) => suggestNames(payload)),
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
