import {
  pigCast, pigLandmarks, pigZones, type DirectionRequest, type StoryRequest, type Visit,
} from "@casting-cubes/contracts"
import { placeAt, zoneSize } from "@casting-cubes/story/landmarks"
import { clearance, closestPass } from "@casting-cubes/story/routing"
import { distance, inside, occupied, snapshot, type Rover } from "@casting-cubes/story/simulation"
import { commitTurn } from "@casting-cubes/story/storyMemory"
import { Effect } from "effect"
import { nextBeat } from "./story.ts"
import { directEnsemble, witnesses } from "./xrPigs.ts"

// The browser reads the same tale on every run. The agents direct the
// staging, including whose journey to follow on each trip along Hill Road.
const scenes: { rover?: number; goal: Visit["zone"]; cue: string; outcome: string }[] = [
  {
    rover: 1, goal: 0, outcome: "The first pig finished a house of straw.",
    cue: "Once upon a time, a mother pig sent her three little pigs out to seek their fortunes. The first little pig begged a bundle of golden straw and built a house.",
  },
  {
    rover: 4, goal: 0, outcome: "The wolf blew down the straw house and ate the first pig.",
    cue: "A wolf knocked. “Little pig, little pig, let me in!” “Not by the hair on my chinny chin chin!” So the wolf huffed and puffed, blew the straw house down and ate the first little pig.",
  },
  {
    rover: 2, goal: 1, outcome: "The second pig finished a house of sticks.",
    cue: "The second little pig met a man carrying a bundle of prickly sticks. “May I have those for a house?” The man agreed, and soon the pig had woven four walls and a roof.",
  },
  {
    rover: 4, goal: 1, outcome: "The wolf blew down the stick house and ate the second pig.",
    cue: "“Little pig, little pig, let me in!” called the wolf. “Not by the hair on my chinny chin chin!” The wolf huffed and puffed until the sticks flew apart. He ate the second little pig.",
  },
  {
    rover: 3, goal: 2, outcome: "The third pig built a brick house with a chimney.",
    cue: "The third little pig asked a man for a load of bricks. Row by row, the little pig laid them straight and snug, right up to the chimney.",
  },
  {
    rover: 4, goal: 2, outcome: "The wolf could not blow the brick house down.",
    cue: "“Let me in!” “Not by the hair on my chinny chin chin!” “Then I’ll huff and I’ll puff and I’ll blow your house down!” The wolf puffed till he was dizzy. Not one brick budged.",
  },
  {
    goal: 3, outcome: "The wolf proposed six. The pig set out at five for turnips.",
    cue: "“I know a fine field of turnips,” said the wolf. “I’ll call for you at six.” At five, the little pig was already on the road, basket in hand.",
  },
  {
    goal: 2, outcome: "The pig was home before six. The wolf suggested apples.",
    cue: "At six the wolf knocked. “Ready?” “I’ve been and come back again,” said the pig. “There’s a whole pot of turnips for dinner!” The wolf tried again. “How about apples tomorrow at five?”",
  },
  {
    goal: 3, outcome: "The wolf found the third pig up the apple tree.",
    cue: "At four the pig hurried to the apple tree in Merry-garden. But the branches were high, and before the pig could climb down, there was the wolf beneath the tree.",
  },
  {
    goal: 2, outcome: "The pig escaped by throwing an apple for the wolf to chase.",
    cue: "“Want a taste?” The pig threw an apple so far that while the wolf ran after it, the pig scampered home. Next the wolf suggested a visit to Shanklin fair at three.",
  },
  {
    goal: 3, outcome: "The pig rolled down the hill in a butter churn and frightened the wolf.",
    cue: "Early again, the pig bought a butter churn at the fair. Seeing the wolf on the hill, the pig climbed inside. Down rolled the churn, rumbling and rattling, and away ran the terrified wolf!",
  },
  {
    goal: 2, outcome: "The wolf fell into the pot. The third pig ate him for supper.",
    cue: "“That was me in the churn!” laughed the pig at home. Furious, the wolf came down the chimney, straight into a boiling pot. The little pig had wolf for supper and lived happily ever after.",
  },
]

function fail(message: string) {
  return Effect.fail({ _tag: "StoryError" as const, message })
}

function cast(poses: DirectionRequest["rovers"]): Rover[] {
  return poses.toSorted((a, b) => a.id - b.id).map(p => ({
    ...p, status: "Idle", target: { x: p.x, y: p.y },
  }))
}

function validCast(actors: Rover[]) {
  return actors.every((r, i) => r.id === i + 1 && inside(r) && !occupied(actors, r.id, r))
}

// Eaten pigs remain real obstacles, but cannot speak or witness later turns.
function onStage(actors: Rover[], completed: number) {
  const eaten = completed >= 4 ? 2 : completed >= 2 ? 1 : 0
  return actors.filter(r => r.id > eaten)
}

// A corner is a suggestion. A different clear spot inside the same outline
// counts too. Prefer a single unobstructed drag when one is available.
function destinations(actors: Rover[], live: Rover[], ids: number[], goal: Visit["zone"]) {
  const zone = pigZones[goal]
  const options: StoryRequest["choices"][number][] = []
  const straight: typeof options = []
  for (const actor of live.filter(r => ids.includes(r.id))) {
    const origin = placeAt(actor, pigZones)
    const rover = actor.id
    const others = actors.filter(r => r.id !== rover)
    for (const dx of [-1, 1]) for (const dy of [-1, 1]) {
      const corner = `${dy < 0 ? "upper" : "lower"} ${dx < 0 ? "left" : "right"}`
      // Allow more space for a second cube if the first stopped in the middle.
      const end = [12, 5].map(inset => ({
        x: zone.x + dx * (zoneSize.width / 2 - inset), y: zone.y + dy * (zoneSize.height / 2 - inset),
        heading: actor.heading,
      })).find(p => distance(actor, p) >= 12 && !occupied(actors, rover, p))
      if (!end) continue
      const option: StoryRequest["choices"][number] = [{
        rover, primitives: [corner], end, origin, departure: origin === goal ? undefined : origin,
        visit: { zone: goal, relation: origin === goal ? "stay" : "arrive" },
        witnesses: witnesses(live, rover, end),
      }]
      options.push(option)
      if (others.every(other => closestPass([actor, end], [other]) >= clearance)) straight.push(option)
    }
  }
  const available = straight.length ? straight : options
  const roomy = available.filter(([move]) => actors.every(r => r.id === move.rover || distance(r, move.end) >= clearance + 8))
  return roomy.length ? roomy : available
}

export function directPigs({ session, rovers, arrival, ensemble = false }: DirectionRequest) {
  return Effect.gen(function* () {
    const actors = cast(rovers)
    if (!validCast(actors)) {
      return yield* fail("Place cubes 1–4 on the playable mat, at least 33 dots apart.")
    }
    const { pending } = session
    let { history, characters } = session
    if (pending) {
      if (ensemble && history.at(-1)?.change?.open === "") return yield* fail("The story has ended. Start over to perform again.")
      const arrived = cast(arrival?.length ? arrival : rovers)
      const starts = pending.starts && cast(pending.starts)
      if (ensemble && (!arrival?.length || !starts || !validCast(starts) || !validCast(arrived))) {
        return yield* fail("Check the saved direction and all four cubes at arrival.")
      }
      if (!ensemble && (starts || pending.actions.length !== 1)) return yield* fail("Continue this group with ensemble enabled.")
      for (const { rover, visit } of pending.actions) {
        const actor = arrived[rover - 1]
        if (!actor || actor.id !== rover || actor.status === "Arrived" || !visit ||
          placeAt(actor, pigZones) !== visit.zone || (starts && distance(actor, starts[rover - 1]) === 0)) {
          return yield* fail("Finish each requested move inside its highlighted landmark first.")
        }
        arrived[rover - 1] = { ...actor, status: "Arrived" }
      }
      // A later detour or retry must not change who witnessed the completed turn.
      const live = ensemble ? arrived : onStage(arrived, history.length)
      const actions = pending.actions.map(a => ({
        ...a, primitives: ensemble ? a.primitives : ["Fist move"], witnesses: witnesses(live, a.rover, arrived[a.rover - 1]),
      }))
      const completed = commitTurn(session, { ...pending, actions }, live, pigZones, pigLandmarks)
      if (!completed) return yield* fail("Check the performing cube and try again.")
      history = completed.history
      characters = completed.characters
    }
    if (ensemble) return yield* directEnsemble(actors, { history, characters })
    const scene = scenes[history.length]
    if (!scene) return yield* fail("The story has ended. Start over to perform again.")
    const live = onStage(actors, history.length)
    const { goal } = scene
    const ids = scene.rover ? [scene.rover] : goal === 3 ? [3, 4] : [history.at(-1)!.actions[0].rover]
    const choices = destinations(actors, live, ids, goal)
    if (!choices.length) return yield* fail(`Make room inside ${pigLandmarks[goal]} and try again.`)
    const beat = yield* nextBeat({
      story: "The Three Little Pigs. Each pig seeks a home. The hungry wolf wants a way in.",
      history, characters: characters.filter(c => live.some(r => r.id === c.rover)),
      cast: pigCast, landmarks: pigLandmarks, purposes: ["Build in straw", "Build in sticks", "Resist the wolf", "Outwit the wolf"],
      state: snapshot(live), library: [], choices,
      zones: pigZones.map(z => ({ ...z, occupants: live.filter(r => placeAt(r, pigZones) === z.id).map(r => r.id) })),
    }, { pigCue: scene })
    const [{ rover, primitives }] = beat.actions
    const [{ end: { x, y } }] = choices.find(([a]) => a.rover === rover && a.primitives[0] === primitives[0])!
    return {
      number: history.length + 1, total: scenes.length, rover, goal, spot: { x, y },
      direction: `Move #${rover} ${pigCast[rover - 1]} inside ${pigLandmarks[goal]}, near the ${primitives[0]}.`,
      narration: beat.narration, cast: pigCast, landmarks: pigLandmarks, zones: pigZones,
      session: { history, characters, pending: beat },
    }
  })
}
