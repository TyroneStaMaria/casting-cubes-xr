import { encounterRange, type CharacterMemory, type StoryBeat, type StoryResult } from "@casting-cubes/contracts"
import { placeAt, type Zone } from "./landmarks.ts"
import { distance, type Rover } from "./simulation.ts"

export type StorySession = {
  history: readonly StoryBeat[]
  characters: readonly CharacterMemory[]
  cast?: readonly string[]
  landmarks?: readonly string[]
  purposes?: readonly string[]
}

export function commitTurn(session: StorySession, turn: StoryResult, rovers: Rover[], zones: readonly Zone[],
  landmarks: readonly string[], locate = placeAt) {
  const { actions, narration, plot, gateSignal, change, perspectives, words } = turn
  const poses = new Map(rovers.map(r => [r.id, r]))
  if (actions.some(a => poses.get(a.rover)?.status !== "Arrived")) return

  const history = [...session.history, { actions, narration, plot, gateSignal, change }]
  const characters = new Map(session.characters.map(c => [c.rover, c]))
  for (const rover of rovers) {
    const self = rover.id
    const observations = actions.filter(a => a.rover === self || a.witnesses?.includes(self))
    if (!observations.length) continue
    const previous = characters.get(self)
    const isActor = self === change.actor
    const addressed = self === change.other && observations.some(a => a.rover === change.actor)
    const update = isActor ? perspectives.actor : addressed ? perspectives.other : undefined
    const other = isActor ? change.other : change.actor
    let relationships = previous?.relationships ?? []
    if (other !== null && update?.relationship.trim()) {
      relationships = [...relationships.filter(r => r.other !== other), { other, view: update.relationship.trim() }]
    }
    const memories = [...(previous?.memories ?? [])]
    for (const { rover: actor, primitives } of observations) {
      // A passing witness needn't know where the performer ended up.
      const performer = poses.get(actor)!
      const zone = distance(rover, performer) <= encounterRange ? locate(performer, zones) : undefined
      memories.push({
        turn: history.length, kind: actor === self ? "did" : "saw", actor, primitives,
        at: zone === undefined ? undefined : landmarks[zone],
        deed: actor === self && isActor ? change.deed : undefined,
        words: actor === change.actor && (isActor || addressed) ? words : undefined,
      })
    }
    characters.set(self, {
      rover: self, relationships, memories,
      outlook: update ? { goal: update.goal, feeling: update.feeling, belief: update.belief } : previous?.outlook,
    })
  }
  return {
    history, characters: [...characters.values()], cast: turn.cast ?? session.cast,
    landmarks: turn.landmarks ?? session.landmarks, purposes: turn.purposes ?? session.purposes,
  }
}
