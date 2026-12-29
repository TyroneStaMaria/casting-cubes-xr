import { farmLandmarks, farmPurposes, type StoryRequest, type StoryResult, type XrSetup } from "@casting-cubes/contracts"
import { placeAt } from "./landmarks.ts"
import { choicesFor, sameSequence, snapshot, type Rover } from "./simulation.ts"
import type { StorySession } from "./storyMemory.ts"

// The browser and the XR service offer exactly the same safe groups. A model
// response identifies one of these plans and never supplies a route itself.
export function planTurn(actors: Rover[], current: StorySession, setup: XrSetup, guidance: StoryRequest["guidance"]) {
  const { story, library, farm, zones } = setup
  const { history } = current
  const { groups, repeatsLast } = choicesFor(actors, library, history, farm, zones, guidance)
  const choices = groups.map(group => group.map(p => p.action))
  const offered = new Set(choices.flatMap(group => group.flatMap(c => c.primitives)))
  const payload: StoryRequest = {
    story, history, state: snapshot(actors), beatNumber: history.length + 1,
    cast: current.cast?.slice(0, actors.length),
    characters: current.characters.filter(c => actors.some(r => r.id === c.rover)),
    guidance, farm, landmarks: farm ? farmLandmarks : current.landmarks, purposes: farm ? farmPurposes : current.purposes,
    zones: zones.map(z => ({ ...z, occupants: actors.filter(r => placeAt(r, zones) === z.id).map(r => r.id) })),
    library: library.filter(m => offered.has(m.name)), choices,
  }

  function resolve(result: StoryResult) {
    const { actions } = result
    const group = groups.find(plans => plans.length === actions.length && plans.every(({ action }, i) =>
      action.rover === actions[i].rover && sameSequence(action.primitives, actions[i].primitives)))
    if (!group) return
    const beat = {
      ...result, start: payload.state,
      actions: group.map(({ action: { rover, primitives, departure, visit, proximity, witnesses } }) =>
        ({ rover, primitives, departure, visit, proximity, witnesses })),
    }
    return { beat, group, repeatsLast }
  }

  return { payload, resolve }
}
