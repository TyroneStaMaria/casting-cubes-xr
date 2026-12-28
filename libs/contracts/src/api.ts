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

// Zone IDs index these names regardless of where the human places them.
export const farmLandmarks = ["Barn", "Gate", "Haystack", "Pond"] as const
export const LandmarkName = Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(16))
const LandmarkNames = Schema.Array(LandmarkName).check(Schema.isBetweenLength(4, 4))
const ZoneId = Schema.Literals([0, 1, 2, 3])
const Visit = Schema.Struct({
  zone: ZoneId,
  relation: Schema.Literals(["arrive", "approach", "pass", "stay", "leave", "face"]),
})
export type Visit = typeof Visit.Type

// Farm roles follow rover IDs. Each animal has a favorite place for its dance.
export const farmAnimals = [
  { name: "Cow", sound: "Moo", home: 2 },
  { name: "Duck", sound: "Quack", home: 3 },
  { name: "Pig", sound: "Oink", home: 0 },
  { name: "Sheep", sound: "Baa", home: 2 },
  { name: "Horse", sound: "Neigh", home: 1 },
  { name: "Hen", sound: "Cluck", home: 0 },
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
  visit: Schema.optional(Visit),
  landmarks: Schema.optional(LandmarkNames),
})
export type StoryBeat = typeof StoryBeat.Type

// Sequences reference the library by name so each drawn path is sent only once.
const StoryRequest = Schema.Struct({
  story: Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(1500)),
  farm: Schema.optional(Schema.Boolean),
  beatNumber: Schema.optional(Schema.Int.check(Schema.isGreaterThan(0))),
  landmarks: Schema.optional(LandmarkNames),
  history: Schema.Array(StoryBeat).check(Schema.isMaxLength(8)),
  state: SimulatorState,
  library: Schema.Array(Primitive).check(Schema.isMinLength(1)),
  choices: Schema.Array(Schema.Struct({
    rover: RoverId,
    primitives: Sequence,
    origin: Schema.optional(ZoneId),
    visit: Schema.optional(Visit),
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
