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
export const farmGate = 1
// In LLM-led mode each cube keeps its role for the whole tale.
export const pigCast = ["First Pig", "Second Pig", "Third Pig", "Wolf"] as const
export const pigLandmarks = ["Straw House", "Stick House", "Brick House", "Hill Road"] as const
export const pigZones = [
  { id: 0, x: 158, y: 194 },
  { id: 1, x: 250, y: 194 },
  { id: 2, x: 342, y: 194 },
  { id: 3, x: 250, y: 306 },
] as const
export const GateSignal = Schema.Literals(["Call back", "Use a silent sign"])
export type GateSignal = typeof GateSignal.Type
export const signalTurn = 3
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
const RoverIds = Schema.Array(RoverId).check(Schema.isMaxLength(maxRobots))
export const maxSamples = 64

// Solo paths are actor-relative. XR group drags share one offset in mat coordinates.
// Unity serializes an unset array as [], so only nonempty members bind a group.
const movement = { name: Name, members: Schema.optional(RoverIds) }
export const Primitive = Schema.Union([
  Schema.Struct({ ...movement, kind: Schema.Literal("move"), dots: Schema.Int }),
  Schema.Struct({ ...movement, kind: Schema.Literal("turn"), degrees: Schema.Int }),
  Schema.Struct({
    ...movement, kind: Schema.Literal("path"),
    samples: Schema.Array(Sample).check(Schema.isBetweenLength(2, maxSamples)),
  }),
])
export type Primitive = typeof Primitive.Type
export type Sample = typeof Sample.Type

export const storyTurns = 12
export const maxSteps = 3
export const encounterRange = 65
const Sequence = Schema.Array(Name).check(Schema.isBetweenLength(1, maxSteps))
export const maxRoleLength = 12
export const RoleName = Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(maxRoleLength))
// Cast entries follow rover IDs, starting with Rover 1.
const Cast = Schema.Array(RoleName).check(Schema.isBetweenLength(minRobots, maxRobots))

// One decision per completed turn. An empty open field means the problem is solved.
const Detail = Schema.String.check(Schema.isPattern(/\S/), Schema.isBetweenLength(1, 120))
export const StoryChange = Schema.Struct({
  actor: RoverId,
  other: Schema.NullOr(RoverId),
  kind: Schema.optional(Schema.Literals(["invitation", "deed"])),
  motive: Detail,
  deed: Detail,
  effect: Detail,
  open: Schema.String.check(Schema.isMaxLength(120)),
  cost: Schema.String.check(Schema.isMaxLength(80)),
})
export type StoryChange = typeof StoryChange.Type

// Only the actor and an addressed witness can change their outlook on each other.
const Outlook = Schema.Struct({ goal: Detail, feeling: Detail, belief: Detail })
const Perspective = Schema.Struct({ ...Outlook.fields, relationship: Schema.String.check(Schema.isMaxLength(120)) })
export const Perspectives = Schema.Struct({ actor: Perspective, other: Schema.NullOr(Perspective) })
export const Dialogue = Schema.String.check(Schema.isMaxLength(180))
const CharacterMemory = Schema.Struct({
  rover: RoverId,
  outlook: Schema.optional(Outlook),
  relationships: Schema.Array(Schema.Struct({ other: RoverId, view: Detail })).check(Schema.isMaxLength(maxRobots - 1)),
  memories: Schema.Array(Schema.Struct({
    turn: Schema.Int.check(Schema.isBetween({ minimum: 1, maximum: storyTurns })),
    kind: Schema.Literals(["did", "saw"]),
    actor: RoverId,
    primitives: Sequence,
    at: Schema.optional(LandmarkName),
    deed: Schema.optional(Detail),
    words: Schema.optional(Dialogue),
  })).check(Schema.isMaxLength(storyTurns * maxRobots)),
})
export type CharacterMemory = typeof CharacterMemory.Type

const action = {
  rover: RoverId,
  primitives: Sequence,
  departure: Schema.optional(ZoneId),
  visit: Schema.optional(Visit),
  proximity: Schema.optional(Proximity),
  witnesses: Schema.optional(RoverIds),
}
const StoryBeat = Schema.Struct({
  narration: Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(800)),
  // The first farm turn keeps the mystery and its first clue across requests.
  plot: Schema.optional(Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(320))),
  // The performing animal's decision becomes part of the story only on arrival.
  gateSignal: Schema.optional(GateSignal),
  change: Schema.optional(StoryChange),
  actions: Schema.Array(Schema.Struct(action)).check(Schema.isBetweenLength(1, maxRobots)),
  landmarks: Schema.optional(LandmarkNames),
  purposes: Schema.optional(LandmarkNames),
  cast: Schema.optional(Cast),
})
export type StoryBeat = typeof StoryBeat.Type

// Only one animal can arrive per turn. Keep its credit when the cast changes.
export function gateProgress<T extends { id: number }>(rovers: readonly T[], history: readonly Pick<StoryBeat, "actions">[]) {
  const visited = new Set<number>()
  for (const { actions } of history) {
    const arrivals = actions.filter(a => a.visit?.zone === farmGate && a.visit.relation === "arrive")
    if (arrivals.length === 1) visited.add(arrivals[0].rover)
  }
  return { arrived: rovers.filter(r => visited.has(r.id)), waiting: rovers.filter(r => !visited.has(r.id)) }
}

// Proposed perspectives stay out of shared history and the review log.
const StoryResult = Schema.Struct({
  ...StoryBeat.fields,
  change: StoryChange,
  perspectives: Perspectives,
  words: Schema.optional(Dialogue),
  model: Schema.String,
  usage: Schema.optional(Schema.Struct({ input: Schema.Int, output: Schema.Int, calls: Schema.Int })),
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
    id: ZoneId, x: Schema.Int, y: Schema.Int, occupants: Schema.optional(RoverIds),
  })).check(Schema.isMaxLength(4))),
  guidance: Schema.optional(Schema.Struct({ performers: RoverIds, goal: Schema.optional(ZoneId) })),
  cast: Schema.optional(Cast),
  history: Schema.Array(StoryBeat).check(Schema.isMaxLength(storyTurns - 1)),
  characters: Schema.optional(Schema.Array(CharacterMemory).check(Schema.isMaxLength(maxRobots))),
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

// A browser can share the opening and demonstrations. Poses and permissions to
// move always come from the local Unity playground.
const XrSetup = Schema.Struct({
  story: StoryRequest.fields.story,
  farm: Schema.Boolean,
  library: Schema.Array(Primitive).check(Schema.isMaxLength(12)),
  zones: Schema.Array(Schema.Struct({ id: ZoneId, x: Schema.Int, y: Schema.Int })).check(Schema.isMaxLength(4)),
})
export type XrSetup = typeof XrSetup.Type

// A custom story reserves empty slots for cubes that have not joined yet.
const XrCast = Schema.Array(Schema.Union([RoleName, Schema.Literal("")])).check(Schema.isBetweenLength(1, maxRobots))
// Keep the optional fields in memories intact across Unity JsonUtility round trips.
// Unity adopts this proposed session only after all the performers have arrived.
const XrSession = Schema.fromJsonString(Schema.Struct({
  history: Schema.Array(StoryBeat).check(Schema.isMaxLength(storyTurns)),
  characters: Schema.Array(CharacterMemory).check(Schema.isMaxLength(maxRobots)),
  cast: Schema.optional(XrCast),
  landmarks: Schema.optional(LandmarkNames),
  purposes: Schema.optional(LandmarkNames),
}))
const XrPose = Schema.Struct({ x: Schema.Finite, y: Schema.Finite, heading: Schema.Finite })
const XrRequest = Schema.Struct({
  // Sharing just an opening and map is fine. Performing requires a taught movement.
  setup: Schema.Struct({ ...XrSetup.fields, library: XrSetup.fields.library.check(Schema.isMinLength(1)) }),
  session: XrSession,
  rovers: Schema.Array(Schema.Struct({ id: RoverId, ...XrPose.fields })).check(Schema.isBetweenLength(1, maxRobots)),
  performers: RoverIds,
  goal: Schema.Literals([-1, 0, 1, 2, 3]),
})
export type XrRequest = typeof XrRequest.Type
const XrCue = Schema.Struct({
  number: Schema.Int,
  narration: StoryBeat.fields.narration,
  cast: XrCast,
  landmarks: LandmarkNames,
  tracks: Schema.Array(Schema.Struct({
    rover: RoverId, primitives: Sequence, path: Schema.Array(XrPose),
  })).check(Schema.isBetweenLength(1, maxRobots)),
  session: XrSession,
})

// A direction contains a destination and a proposed checkpoint. Neither client
// receives a motor command or a path to play.
const PigId = Schema.Int.check(Schema.isBetween({ minimum: 1, maximum: pigCast.length }))
const PigPoses = Schema.Array(Schema.Struct({ id: PigId, ...XrPose.fields })).check(Schema.isBetweenLength(4, 4))
// The user chooses where to stop within the outline. Settle the proposed beat
// with those measured poses before asking the agents for the next direction.
const DirectionSession = Schema.fromJsonString(Schema.Struct({
  history: StoryRequest.fields.history,
  characters: Schema.Array(CharacterMemory).check(Schema.isMaxLength(4)),
  // Even a partner staying at the same house must take part in the drag.
  pending: Schema.optional(Schema.Struct({ ...StoryResult.fields, starts: Schema.optional(PigPoses) })),
}))
const DirectionRequest = Schema.Struct({
  session: DirectionSession,
  rovers: PigPoses,
  // Only clients that can lasso and stage an entire group request an ensemble.
  ensemble: Schema.optional(Schema.Boolean),
  // JsonUtility sends [] for an unset array on the first turn.
  arrival: Schema.optional(Schema.Union([Schema.Tuple([]), PigPoses])),
})
export type DirectionRequest = typeof DirectionRequest.Type
const mark = {
  rover: PigId,
  goal: ZoneId,
  spot: Schema.Struct({ x: Schema.Finite, y: Schema.Finite }),
}
const Direction = Schema.Struct({
  number: Schema.Int,
  total: Schema.Int,
  ...mark,
  performers: Schema.optional(Schema.Array(Schema.Struct(mark)).check(Schema.isBetweenLength(1, pigCast.length))),
  direction: Schema.String,
  narration: StoryBeat.fields.narration,
  cast: Cast.check(Schema.isBetweenLength(4, 4)),
  landmarks: LandmarkNames,
  zones: XrSetup.fields.zones.check(Schema.isMinLength(4)),
  session: DirectionSession,
})
export type Direction = typeof Direction.Type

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
  HttpApiEndpoint.put("shareSetup", "/story/xr/setup", { payload: XrSetup, error: StoryError }),
  HttpApiEndpoint.get("loadSetup", "/story/xr/setup", { success: Schema.NullOr(XrSetup) }),
  HttpApiEndpoint.post("prepareXr", "/story/xr/prepare", {
    payload: XrRequest, success: XrCue, error: StoryError,
  }),
  HttpApiEndpoint.post("direct", "/story/direct", {
    payload: DirectionRequest, success: Direction, error: StoryError,
  }),
)

export const Api = HttpApi.make("CastingCubes")
  .annotate(OpenApi.Title, "Casting Cubes API")
  .add(system, simulator, story)
