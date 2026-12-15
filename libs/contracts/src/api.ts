import { Schema } from "effect"
import { HttpApi, HttpApiEndpoint, HttpApiGroup, HttpApiSchema, OpenApi } from "effect/http-api"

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

const RoverId = Schema.Literals([1, 2])
const Point = Schema.Struct({ x: Schema.Int, y: Schema.Int })
export const Action = Schema.Literals([
  "straight", "turn", "spin", "curve", "meander", "run",
  "face", "approach", "retreat", "examine", "avoid", "follow", "chase", "encircle",
  "left", "right", "up", "down", "center",
])
export type Action = typeof Action.Type

export const StoryInput = Schema.Struct({
  speaker: Schema.Literals(["Narrator", "Rover 1", "Rover 2"]),
  text: Schema.String.check(Schema.isMaxLength(1500)),
  moves: Schema.Array(Schema.Struct({ rover: RoverId, from: Point, to: Point })).check(Schema.isMaxLength(2)),
}).check(Schema.makeFilter(input => input.text.trim() !== "" || input.moves.length > 0))
export type StoryInput = typeof StoryInput.Type

const Line = Schema.String.check(Schema.isPattern(/\S/))
export const StoryReply = Schema.Struct({
  narration: Line,
  dialogue: Schema.Array(Schema.Struct({ rover: RoverId, text: Line })).check(Schema.isMaxLength(2)),
  moves: Schema.Array(Schema.Struct({ rover: RoverId, action: Action })).check(Schema.isMaxLength(2)),
})
export type StoryReply = typeof StoryReply.Type

const StoryRequest = Schema.Struct({
  history: Schema.Array(Schema.Struct({ human: StoryInput, reply: StoryReply })).check(Schema.isMaxLength(10)),
  human: StoryInput,
  state: SimulatorState,
})
export type StoryRequest = typeof StoryRequest.Type

const story = HttpApiGroup.make("story").add(
  HttpApiEndpoint.post("turn", "/story/turn", {
    payload: StoryRequest,
    success: StoryReply,
    error: Schema.Struct({ _tag: Schema.Literal("StoryError"), message: Schema.String }).pipe(HttpApiSchema.status(503)),
  }),
)

export const Api = HttpApi.make("CastingCubes")
  .annotate(OpenApi.Title, "Casting Cubes API")
  .add(system, simulator, story)
