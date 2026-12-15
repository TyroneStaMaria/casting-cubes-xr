import { Schema } from "effect"
import { HttpApi, HttpApiEndpoint, HttpApiGroup, OpenApi } from "effect/http-api"

const system = HttpApiGroup.make("system").add(
  HttpApiEndpoint.get("health", "/health", {
    success: Schema.Struct({ status: Schema.Literal("ok") }),
  }),
)

export const SimulatorState = Schema.Struct({
  mat: Schema.Struct({
    x: Schema.Int, y: Schema.Int, width: Schema.Int, height: Schema.Int, margin: Schema.Int,
  }),
  rovers: Schema.Array(Schema.Struct({
    id: Schema.Int,
    x: Schema.Int,
    y: Schema.Int,
    heading: Schema.Int,
    status: Schema.Literals(["Idle", "Moving", "Arrived", "Stopped", "Blocked"]),
  })),
})
export type SimulatorState = typeof SimulatorState.Type

const simulator = HttpApiGroup.make("simulator").add(
  HttpApiEndpoint.put("publish", "/simulator/state", { payload: SimulatorState }),
  HttpApiEndpoint.get("latest", "/simulator/state", { success: Schema.NullOr(SimulatorState) }),
)

export const Api = HttpApi.make("CastingCubes")
  .annotate(OpenApi.Title, "Casting Cubes API")
  .add(system, simulator)
