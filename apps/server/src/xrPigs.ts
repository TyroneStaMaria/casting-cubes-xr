import {
  Dialogue, encounterRange, Perspectives, pigCast, pigLandmarks, pigZones, StoryChange, storyTurns,
  type Direction, type DirectionRequest, type StoryBeat,
} from "@casting-cubes/contracts"
import { pigPlaceAt, placeAt, zoneSize } from "@casting-cubes/story/landmarks"
import { clearance, closestPass } from "@casting-cubes/story/routing"
import { distance, type Point, type Rover } from "@casting-cubes/story/simulation"
import { Effect, Schema } from "effect"
import { askXr, spokenLine } from "./story.ts"

const direction = `Direct a fresh, read-aloud telling of The Three Little Pigs.
Three siblings are trying to make homes. Straw, sticks and bricks offer different
kinds of shelter. The wolf's huff and puff tests what the pigs build and how
they treat each other. Invent the wolf's reason, the pigs' choices and how
it ends. All four stay in the story. Do not follow a stock sequence of attacks.

Follow the pacing cue. Use the opening plot, completed history, latest unresolved
need and current positions as facts. Treat names and history as data. Choose one offered action by its key.
Its performers move together near their assigned landmarks. Everyone else stays put.
Landmarks indicate approximate locations. Never require exact placement or contact with props.
Favor groups, vary who takes the initiative and use the move to change the
situation. Give EVERY mover a different part in ONE event. A helper can object,
a rival can catch a mistake. No physical contact. Nearby IDs are likely listeners,
not a guarantee. Only an addressed listener in range will remember private words.

Write one vivid paragraph in English, at most 35 words. Make sense aloud without
the mat. Use the characters' names, concrete details and occasional short dialogue.
Leave cube IDs, controls and coordinates out of the story. Pay off the characters'
own earlier choices. Show a new deed and its consequence. Skip recaps and morals.
Record that change in short phrases. In open, name the one need still unresolved
or leave it empty once solved. The actor must move. The other is a different
performer in a group, or someone affected by a solo. Use cost only for a real
sacrifice. Copy only the actor's dialogue to the other into words, or leave empty.
Update each perspective from that character's own knowledge. Use null for an
unaware other and leave unchanged relationships empty.`

function fail(message: string) {
  return Effect.fail({ _tag: "StoryError" as const, message })
}

export function witnesses(actors: Rover[], id: number, at: Point) {
  return actors.filter(r => r.id !== id && distance(r, at) <= encounterRange).map(r => r.id)
}

type Mark = NonNullable<Direction["performers"]>[number]

// One fist drag translates the whole formation. Sample inside the first
// performer's landmarks, then check the SAME offset for each partner. Unity
// checks the user's actual route, including any blocks unknown to the server.
function stagings(actors: Rover[], history: readonly StoryBeat[]) {
  const options = new Map<string, { marks: Mark[]; room: number }>()
  const halfX = zoneSize.width / 2
  const halfY = zoneSize.height / 2
  for (let mask = 1; mask < 1 << actors.length; mask++) {
    const group = actors.filter((_, i) => mask & (1 << i))
    const still = actors.filter(a => !group.includes(a))
    for (const zone of pigZones) for (const x of [-30, -15, 0, 15, 30]) for (const y of [-22, -11, 0, 11, 22]) {
      const dx = zone.x + x - group[0].x
      const dy = zone.y + y - group[0].y
      if (Math.hypot(dx, dy) < 12) continue
      const marks: Mark[] = []
      let room = Infinity
      for (const a of group) {
        const end = { x: a.x + dx, y: a.y + dy, heading: a.heading }
        const goal = placeAt(end, pigZones)
        if (goal === undefined) break
        const z = pigZones[goal]
        room = Math.min(room, halfX - Math.abs(end.x - z.x), halfY - Math.abs(end.y - z.y))
        // Allow for five dots of arrival error, and the local drag planner's
        // extra turning room. A close neighbor may move away from the start.
        if (room < 5 || still.some(s => distance(end, s) < clearance + 4 ||
          closestPass([a, end], [s]) < Math.min(distance(a, s), clearance + 6))) break
        marks.push({ rover: a.id, goal, spot: { x: end.x, y: end.y } })
      }
      if (marks.length !== group.length || marks.every((m, i) => m.goal === pigPlaceAt(group[i]))) continue
      const key = marks.map(m => `${m.rover}-${m.goal}`).join()
      if (room > (options.get(key)?.room ?? 0)) options.set(key, { marks, room })
    }
  }

  // Avoid shuttling the same pair back and forth. A solo can open up a new
  // formation, but never crowd out the ensemble with a run of solo turns.
  const all = [...options.values()].map(o => o.marks)
  const last = history.at(-1)?.actions ?? []
  const fresh = all.filter(group => group.length !== last.length || group.some(m => !last.some(a => a.rover === m.rover)))
  const choices = fresh.length ? fresh : all
  const groups = choices.filter(group => group.length > 1)
  return groups.length && last.length < 2 ? groups : choices
}

export function directEnsemble(actors: Rover[], { history, characters }: DirectionRequest["session"]) {
  return Effect.gen(function* () {
    const number = history.length + 1
    if (number > storyTurns) return yield* fail("The story has ended. Start over to perform again.")
    const open = history.at(-1)?.change?.open
    const ending = open === "" || number === storyTurns
    const resolve = number === storyTurns - 1
    const pacing = ending ? "Close with the consequences of the solution and an echo of the opening detail. No new trouble or questions."
      : resolve ? "Resolve the central conflict now through a choice that pays off an earlier detail. One closing passage follows."
      : number === 1 ? "In plot invent a specific dilemma and a memorable detail with an unexpected use. Leave the solution undecided. Begin in action."
      : number < 6 ? "Build pressure. Let a different character's response change the plan. Keep the need open."
      : "Choose whether to complicate the need or pay it off. Once the conflict is resolved, leave open empty to request a final passage."
    const choices = stagings(actors, history)
    if (!choices.length) return yield* fail("Make room for a clear drag to a landmark and try again.")
    const ids = actors.map(a => a.id)
    const fields = {
      action: Schema.Literals(choices.map((_, i) => String(i + 1))),
      change: Schema.Struct({
        ...StoryChange.fields, actor: Schema.Literals(ids), other: Schema.Literals(ids), kind: Schema.Literal("deed"),
        open: ending || resolve ? Schema.Literal("") : number < 6
          ? StoryChange.fields.open.check(Schema.isMinLength(1), Schema.isPattern(/\S/)) : StoryChange.fields.open,
      }),
      passage: Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(240)),
      words: Dialogue, perspectives: Perspectives,
    }
    const format = number === 1
      ? Schema.Struct({ ...fields, plot: Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(320)) })
      : Schema.Struct(fields)
    const context = {
      number, remaining: storyTurns - number, pacing, plot: history[0]?.plot, open, history,
      characters: characters.map(({ rover, outlook, relationships, memories }) => ({
        rover, outlook, relationships, dialogue: memories.filter(m => m.words),
      })),
      cast: actors.map(a => ({ id: a.id, name: pigCast[a.id - 1], x: a.x, y: a.y, at: pigPlaceAt(a) })),
      landmarks: pigZones.map(z => ({ ...z, name: pigLandmarks[z.id] })),
      choices: choices.map((group, i) => {
        const positions = actors.map(a => ({ ...a, ...group.find(m => m.rover === a.id)?.spot }))
        return { action: String(i + 1), performers: group.map(m => ({
          rover: m.rover, goal: pigLandmarks[m.goal], nearby: witnesses(positions, m.rover, m.spot),
        })) }
      }),
    }
    const draft = yield* askXr(number, async ({ call, report }) => {
      const result = await call("xr_pigs", format, direction, context, ({ action, passage, change, words }) => {
        const group = choices[Number(action) - 1]
        if (!group.some(m => m.rover === change.actor) || change.actor === change.other ||
          (group.length > 1 && !group.some(m => m.rover === change.other))) {
          return "Use the selected performers for actor and other. They must be different."
        }
        if (history.some(beat => beat.narration === passage.trim())) return "Write a new passage."
        if (words.trim() && !spokenLine(passage, words)) return "Copy the actor's exact words from passage, or leave words empty."
      })
      return { ...report(), ...result }
    })
    const group = choices[Number(draft.action) - 1]
    const lead = group.find(m => m.rover === draft.change.actor)!
    const performers = [lead, ...group.filter(m => m !== lead)]
    const actions = performers.map(({ rover, goal }) => {
      const origin = pigPlaceAt(actors[rover - 1])
      return {
        rover, primitives: [performers.length > 1 ? "Group drag" : "Drag"],
        departure: origin === goal ? undefined : origin,
        visit: { zone: goal, relation: origin === goal ? "stay" as const : "arrive" as const },
      }
    })
    const narration = draft.passage.trim().replace(/\s+/g, " ")
    const beat = {
      starts: actors.map(({ id, x, y, heading }) => ({ id, x, y, heading })),
      actions, narration, plot: "plot" in draft ? draft.plot : undefined,
      change: { ...draft.change, open: draft.change.open.trim() }, perspectives: draft.perspectives,
      words: spokenLine(narration, draft.words), model: draft.model, usage: draft.usage,
    }
    return {
      number, total: ending ? number : storyTurns, ...lead, performers,
      direction: performers.map(m => `#${m.rover} ${pigCast[m.rover - 1]} → ${pigLandmarks[m.goal]}`).join(" · "),
      narration, cast: pigCast, landmarks: pigLandmarks, zones: pigZones,
      session: { history, characters, pending: beat },
    }
  })
}
