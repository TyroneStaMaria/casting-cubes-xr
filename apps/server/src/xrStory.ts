import { farmAnimals, farmGate, farmLandmarks, storyTurns, type XrRequest, type XrSetup } from "@casting-cubes/contracts"
import { overlaps } from "@casting-cubes/story/landmarks"
import { simplify } from "@casting-cubes/story/motion"
import { planTurn } from "@casting-cubes/story/planTurn"
import { inside, occupied, positionZone, type Rover } from "@casting-cubes/story/simulation"
import { commitTurn } from "@casting-cubes/story/storyMemory"
import { Effect } from "effect"
import { nextBeat } from "./story.ts"

function fail(message: string) {
  return Effect.fail({ _tag: "StoryError" as const, message })
}

export function checkSetup({ farm, zones, library }: XrSetup) {
  if (farm && !zones.some(z => z.id === farmGate)) return fail("Place the Gate before starting the farm story.")
  for (const z of zones) {
    const p = positionZone(z.id, z, farm)
    if (p.x !== z.x || p.y !== z.y || overlaps(z, zones) || zones.filter(other => other.id === z.id).length > 1) {
      return fail("Keep landmarks separate and inside the playable mat.")
    }
  }
  if (new Set(library.map(m => m.name.trim().toLowerCase())).size !== library.length) {
    return fail("Use a different name for each movement.")
  }
  // Bound the work before expanding external samples into per-dot routes.
  for (const move of library) {
    if (move.members?.length) {
      if (move.members.length < 2 || new Set(move.members).size !== move.members.length) {
        return fail("Select two or more different cubes for a group movement.")
      }
      if (move.kind !== "turn" && (move.kind !== "path" || move.samples.length !== 2 || move.samples[1].ms !== 0)) {
        return fail("Teach a group a straight drag or a turn.")
      }
    }
    if (move.kind === "turn" && (!move.degrees || Math.abs(move.degrees) > 360)) return fail("Use turns of 1–360 degrees.")
    if (move.kind === "move" && (!move.dots || Math.abs(move.dots) > 150)) return fail("Use steps of 1–150 dots.")
    if (move.kind !== "path") continue
    const [start] = move.samples
    if (start.x || start.y || start.ms || move.samples.some((p, i, points) =>
      Math.hypot(p.x, p.y) > 315 || p.ms > 30000 || (i > 0 && p.ms < points[i - 1].ms)) ||
      !move.samples.some(p => Math.hypot(p.x, p.y) >= 3)) {
      return fail("Teach a path on the mat lasting up to 30 seconds.")
    }
  }
  return Effect.void
}

export function prepareXr({ setup, session, rovers, performers, goal }: XrRequest) {
  return Effect.gen(function* () {
    yield* checkSetup(setup)
    if (session.history.length >= storyTurns) return yield* fail("The story has ended. Start over to perform again.")
    const ids = new Set(rovers.map(r => r.id))
    if (ids.size !== rovers.length || performers.some(id => !ids.has(id))) {
      return yield* fail("Check the cube numbers and choose performers inside the playable area.")
    }
    const actors: Rover[] = rovers.toSorted((a, b) => a.id - b.id).map(({ id, x, y, heading }) => ({
      id, x, y, heading, status: "Idle", target: { x, y },
    }))
    if (actors.some(r => !inside(r) || occupied(actors, r.id, r))) {
      return yield* fail("Place the cubes inside the playable mat, at least 33 dots apart.")
    }
    const guidance = { performers, goal: goal === -1 ? undefined : goal }
    if (goal !== -1 && !setup.zones.some(z => z.id === goal)) return yield* fail("Choose a placed landmark.")
    const { payload, resolve } = planTurn(actors, session, setup, guidance)
    if (!payload.choices.length) return yield* fail("No safe route. Change the cast, target or movements.")
    // The model only needs the shape and timing. Resolve and play the full route.
    const promptSamples = 8
    const library = payload.library.map(m => m.kind === "path" && m.samples.length > promptSamples
      ? { ...m, samples: simplify(m.samples, promptSamples) } : m)
    const plan = resolve(yield* nextBeat({ ...payload, library }, { xr: true }))
    if (!plan) return yield* fail("The story chose an unavailable route. Retry this turn.")
    const { beat, group } = plan
    const landmarks = setup.farm ? farmLandmarks : beat.landmarks ?? session.landmarks
    const cast = setup.farm ? farmAnimals.slice(0, Math.max(...ids)).map(a => a.name) : beat.cast ?? session.cast
    if (!cast || !landmarks) return yield* fail("Missing character or place names. Retry this turn.")

    // This endpoint has no live session. Return a candidate checkpoint alongside
    // the route. If Unity stops, it keeps the previous checkpoint and actual poses.
    const proposed = actors.map(actor => {
      const track = group.find(p => p.action.rover === actor.id)
      return track ? { ...actor, ...track.motion.path.at(-1)!, status: "Arrived" as const } : actor
    })
    const checkpoint = commitTurn(session, beat, proposed, setup.zones, landmarks)
    if (!checkpoint) return yield* fail("One of the performers is missing. Retry this turn.")
    return {
      number: checkpoint.history.length, narration: beat.narration, cast, landmarks, session: checkpoint,
      tracks: group.map(({ action, motion }) => ({
        rover: action.rover, primitives: action.primitives, path: motion.path,
      })),
    }
  })
}
