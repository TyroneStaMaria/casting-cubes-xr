import { Schema } from "effect"
import { HttpApi, HttpApiEndpoint, HttpApiGroup, HttpApiSchema, OpenApi } from "effect/http-api"

const system = HttpApiGroup.make("system").add(
  HttpApiEndpoint.get("health", "/health", {
    success: Schema.Struct({ status: Schema.Literal("ok") }),
  }),
)

export const minRobots = 2
export const maxRobots = 6
const RoverId = Schema.Int.check(Schema.isBetween({ minimum: 1, maximum: maxRobots }))

// Farm roles follow rover IDs so the mat and the narrated verse use the same animal.
export const farmAnimals = [
  { name: "Cow", sound: "Moo" },
  { name: "Duck", sound: "Quack" },
  { name: "Pig", sound: "Oink" },
  { name: "Sheep", sound: "Baa" },
  { name: "Horse", sound: "Neigh" },
  { name: "Hen", sound: "Cluck" },
] as const

export const SimulatorState = Schema.Struct({
  mat: Schema.Struct({
    x: Schema.Int, y: Schema.Int, width: Schema.Int, height: Schema.Int, margin: Schema.Int,
  }),
  rovers: Schema.Array(Schema.Struct({
    id: RoverId,
    x: Schema.Int,
    y: Schema.Int,
    heading: Schema.Int,
    status: Schema.Literals(["Idle", "Moving", "Arrived", "Stopped", "Blocked"]),
  })).check(Schema.isBetweenLength(minRobots, maxRobots)),
})
export type SimulatorState = typeof SimulatorState.Type

const simulator = HttpApiGroup.make("simulator").add(
  HttpApiEndpoint.put("publish", "/simulator/state", { payload: SimulatorState }),
  HttpApiEndpoint.get("latest", "/simulator/state", { success: Schema.NullOr(SimulatorState) }),
)

const Name = Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(40))
const Sample = Schema.Struct({ x: Schema.Int, y: Schema.Int, ms: Schema.Int })
export const maxSamples = 64

// All primitives are relative to the actor. In a drawn path, X is forward and Y is right.
export const Primitive = Schema.Union([
  Schema.Struct({ name: Name, kind: Schema.Literal("move"), dots: Schema.Int }),
  Schema.Struct({ name: Name, kind: Schema.Literal("turn"), degrees: Schema.Int }),
  Schema.Struct({
    name: Name, kind: Schema.Literal("path"),
    samples: Schema.Array(Sample).check(Schema.isBetweenLength(2, maxSamples)),
  }),
])
export type Primitive = typeof Primitive.Type
export type Sample = typeof Sample.Type

export const maxSteps = 3
const Sequence = Schema.Array(Name).check(Schema.isBetweenLength(1, maxSteps))

const StoryBeat = Schema.Struct({
  narration: Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(500)),
  rover: RoverId,
  primitives: Sequence,
})
export type StoryBeat = typeof StoryBeat.Type

// Sequences reference the library by name so each drawn path is sent only once.
const StoryRequest = Schema.Struct({
  story: Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(1500)),
  farm: Schema.optional(Schema.Boolean),
  history: Schema.Array(StoryBeat).check(Schema.isMaxLength(8)),
  state: SimulatorState,
  library: Schema.Array(Primitive).check(Schema.isMinLength(1)),
  choices: Schema.Array(Schema.Struct({
    rover: RoverId,
    primitives: Sequence,
    end: Schema.Struct({ x: Schema.Int, y: Schema.Int, heading: Schema.Int }),
  })).check(Schema.isMinLength(1)),
})
export type StoryRequest = typeof StoryRequest.Type

const story = HttpApiGroup.make("story").add(
  HttpApiEndpoint.post("next", "/story/next", {
    payload: StoryRequest,
    success: StoryBeat,
    error: Schema.Struct({ _tag: Schema.Literal("StoryError"), message: Schema.String }).pipe(HttpApiSchema.status(503)),
  }),
)

export const Api = HttpApi.make("CastingCubes")
  .annotate(OpenApi.Title, "Casting Cubes API")
  .add(system, simulator, story)
