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
export const farmPurposes = ["Meet & decide", "Take turns", "Find shelter", "Share water"] as const
export const LandmarkName = Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(16))
const LandmarkNames = Schema.Array(LandmarkName).check(Schema.isBetweenLength(4, 4))
const ZoneId = Schema.Literals([0, 1, 2, 3])
const Visit = Schema.Struct({
  zone: ZoneId,
  relation: Schema.Literals(["arrive", "approach", "pass", "stay", "leave", "face"]),
})
export type Visit = typeof Visit.Type

// One relationship from the actual routes can give the turn its stakes.
const Proximity = Schema.Struct({
  other: RoverId,
  relation: Schema.Literals(["meet", "part", "pass", "near", "closer", "farther", "apart"]),
  before: Schema.Int,
  closest: Schema.Int,
  after: Schema.Int,
  sharedPlace: Schema.optional(ZoneId),
})
export type Proximity = typeof Proximity.Type

// Farm roles follow rover IDs. Each animal has a favorite place.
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

export const storyTurns = 12
export const maxSteps = 3
const Sequence = Schema.Array(Name).check(Schema.isBetweenLength(1, maxSteps))
export const maxRoleLength = 12
export const RoleName = Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(maxRoleLength))
// Cast entries follow rover IDs, starting with Rover 1.
const Cast = Schema.Array(RoleName).check(Schema.isBetweenLength(minRobots, maxRobots))

// One decision per completed turn. An empty open field means the problem is solved.
const Detail = Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(120))
export const StoryChange = Schema.Struct({
  actor: RoverId,
  other: RoverId,
  motive: Detail,
  deed: Detail,
  effect: Detail,
  open: Schema.String.check(Schema.isMaxLength(120)),
  cost: Schema.String.check(Schema.isMaxLength(80)),
})
export type StoryChange = typeof StoryChange.Type

const action = {
  rover: RoverId,
  primitives: Sequence,
  departure: Schema.optional(ZoneId),
  visit: Schema.optional(Visit),
  proximity: Schema.optional(Proximity),
}
const StoryBeat = Schema.Struct({
  narration: Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(800)),
  // The first farm turn keeps the fable's conflict and intended lesson across requests.
  plot: Schema.optional(Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(320))),
  change: Schema.optional(StoryChange),
  evidenceTurn: Schema.optional(Schema.Int.check(Schema.isBetween({ minimum: 1, maximum: storyTurns - 1 }))),
  actions: Schema.Array(Schema.Struct(action)).check(Schema.isBetweenLength(1, maxRobots)),
  landmarks: Schema.optional(LandmarkNames),
  purposes: Schema.optional(LandmarkNames),
  cast: Schema.optional(Cast),
})
export type StoryBeat = typeof StoryBeat.Type

// Generation details belong in the local review, outside the next prompt.
const StoryResult = Schema.Struct({
  ...StoryBeat.fields,
  model: Schema.String,
  usage: Schema.optional(Schema.Struct({ input: Schema.Int, output: Schema.Int })),
})
export type StoryResult = typeof StoryResult.Type

const StoryLog = Schema.Struct({
  filename: Schema.String.check(Schema.isPattern(/^story-\d{4}-\d{2}-\d{2}T\d{2}-\d{2}-\d{2}\.\d{3}Z\.md$/)),
  markdown: Schema.String.check(Schema.isBetweenLength(1, 1_000_000)),
})
export type StoryLog = typeof StoryLog.Type

// Each choice is a complete turn. Its sequences start together and reference the library by name.
const Choice = Schema.Array(Schema.Struct({
  ...action,
  origin: Schema.optional(ZoneId),
  end: Schema.Struct({ x: Schema.Int, y: Schema.Int, heading: Schema.Int }),
})).check(Schema.isBetweenLength(1, maxRobots))

const StoryRequest = Schema.Struct({
  story: Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(1500)),
  farm: Schema.optional(Schema.Boolean),
  beatNumber: Schema.optional(Schema.Int.check(Schema.isBetween({ minimum: 1, maximum: storyTurns }))),
  landmarks: Schema.optional(LandmarkNames),
  purposes: Schema.optional(LandmarkNames),
  zones: Schema.optional(Schema.Array(Schema.Struct({
    id: ZoneId, x: Schema.Int, y: Schema.Int,
  })).check(Schema.isMaxLength(4))),
  cast: Schema.optional(Cast),
  history: Schema.Array(StoryBeat).check(Schema.isMaxLength(storyTurns - 1)),
  state: SimulatorState,
  library: Schema.Array(Primitive).check(Schema.isMinLength(1)),
  choices: Schema.Array(Choice).check(Schema.isMinLength(1)),
})
export type StoryRequest = typeof StoryRequest.Type

const NameRequest = Schema.Struct({
  story: Schema.String.check(Schema.isMaxLength(1500)),
  movement: Primitive,
  avoid: Schema.Array(Name).check(Schema.isMaxLength(12)),
})
export type NameRequest = typeof NameRequest.Type
export const NameSuggestions = Schema.Struct({ names: Schema.Array(Name).check(Schema.isBetweenLength(3, 3)) })
const StoryError = Schema.Struct({ _tag: Schema.Literal("StoryError"), message: Schema.String }).pipe(HttpApiSchema.status(503))

const story = HttpApiGroup.make("story").add(
  HttpApiEndpoint.post("next", "/story/next", {
    payload: StoryRequest,
    success: StoryResult,
    error: StoryError,
  }),
  HttpApiEndpoint.put("saveLog", "/story/log", { payload: StoryLog, error: StoryError }),
  HttpApiEndpoint.post("names", "/story/movement-names", {
    payload: NameRequest,
    success: NameSuggestions,
    error: StoryError,
  }),
)

export const Api = HttpApi.make("CastingCubes")
  .annotate(OpenApi.Title, "Casting Cubes API")
  .add(system, simulator, story)
