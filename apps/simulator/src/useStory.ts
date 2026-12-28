import {
  farmAnimals, farmGate, farmLandmarks, farmPurposes, gateCount, storyTurns, type Primitive, type Visit,
} from "@casting-cubes/contracts"
import { Effect, Result } from "effect"
import { useEffect, useEffectEvent, useMemo, useRef, useState, type Dispatch, type SetStateAction } from "react"
import { client } from "./client"
import { overlaps, placeAt, type Zone } from "./landmarks"
import { poseAt, simplify, trace, type Pose } from "./motion"
import { choicesFor, inside, mat, perform, positionZone, sameSequence, snapshot, type Rover } from "./simulation"
import { useStoryLog, type PlayingTurn } from "./storyLog"
import { commitTurn, type StorySession } from "./storyMemory"

type Draft = { movement: Primitive; original?: Primitive; ideas?: readonly string[] }
type Run = { controller: AbortController; beat?: PlayingTurn }
type Placement = { id: Zone["id"]; preview?: Zone; conflict?: boolean }
const unnamedPlaces = ["Place 1", "Place 2", "Place 3", "Place 4"]
export const farmFable = `Old MacDonald read the roll. “Reach the far Gate in that order, one at a time, before dark!” A voice in the fog called the last name first.`
const startingGate = positionZone(farmGate, { x: mat.x + mat.width / 2, y: mat.y }, true)

const presets: Primitive[] = [
  { kind: "move", name: "Step forward", dots: 35 },
  { kind: "move", name: "Make room", dots: -25 },
  { kind: "turn", name: "Look left", degrees: -90 },
  { kind: "turn", name: "Look right", degrees: 90 },
  { kind: "turn", name: "Turn away", degrees: 180 },
  { kind: "path", name: "Hesitate", samples: [
    { x: 0, y: 0, ms: 0 }, { x: 10, y: 0, ms: 200 }, { x: 10, y: 0, ms: 650 }, { x: 22, y: 0, ms: 900 },
  ] },
]

export function blankMovement(kind: Primitive["kind"]): Primitive {
  if (kind === "move") return { kind, name: "", dots: 35 }
  if (kind === "turn") return { kind, name: "", degrees: 90 }
  return { kind, name: "", samples: [] }
}

export function describe(movement: Primitive) {
  switch (movement.kind) {
    case "move": return `${movement.dots < 0 ? "Backward" : "Forward"} ${Math.abs(movement.dots)} dots`
    case "turn": return `Turn ${movement.degrees < 0 ? "left" : "right"} ${Math.abs(movement.degrees)}°`
    case "path": return `Drawn path · ${((movement.samples.at(-1)?.ms ?? 0) / 1000).toFixed(1)} s`
  }
}

export function useStory(rovers: Rover[], setRovers: Dispatch<SetStateAction<Rover[]>>, selected: Rover, speed: number) {
  const [text, setText] = useState(farmFable)
  const isFarm = text.trim() === farmFable
  const [session, setSession] = useState<StorySession>({ history: [], characters: [] })
  const { history } = session
  const [run, setRun] = useState<Run | null>(null)
  // Show proposed names during playback. Stop discards them with the draft.
  const cast = run?.beat?.cast ?? session.cast
  const landmarks = isFarm ? farmLandmarks : run?.beat?.landmarks ?? session.landmarks ?? unnamedPlaces
  const purposes = isFarm ? farmPurposes : run?.beat?.purposes ?? session.purposes
  const [zones, setZones] = useState<Zone[]>([startingGate])
  const needsGate = isFarm && !zones.some(z => z.id === farmGate)
  const reached = isFarm ? Math.min(rovers.length, gateCount(history)) : 0
  const [placement, setPlacement] = useState<Placement>()
  const conflict = placement?.conflict || (placement?.preview && overlaps(placement.preview, zones))
  const [goal, setGoal] = useState<Visit["zone"]>()
  const [performers, setPerformers] = useState<number[]>([])
  const [library, setLibrary] = useState<Primitive[]>([])
  const availablePresets = useMemo(() => presets.filter(p =>
    !library.some(m => m.name.toLowerCase() === p.name.toLowerCase())), [library])
  const [draft, setDraft] = useState<Draft | null>(null)
  const [naming, setNaming] = useState<AbortController>()
  const [recording, setRecording] = useState<Primitive | null>(null)
  const [preview, setPreview] = useState<{ pose: Pose; path: Pose[] } | null>(null)
  const movement = recording ?? draft?.movement
  const demonstration = useMemo(() => movement && trace(selected, movement), [selected, movement])
  const frame = useRef(0)
  const log = useStoryLog()
  const [error, setError] = useState("")
  const moving = rovers.some(r => r.status === "Moving")
  const busy = moving || !!run || !!preview || !!recording
  const finished = history.length >= storyTurns
  const canPlay = !finished && !!text.trim() && !!library.length && !draft && !busy && !placement && !needsGate
  const beat = run?.beat ?? history.at(-1)

  function stepFor(id: number) {
    const motion = rovers.find(r => r.id === id)?.motion
    return motion?.ends.findIndex(end => motion.progress < end)
  }

  function roleFor(id: number) {
    return isFarm ? farmAnimals[id - 1].name : cast?.[id - 1]
  }

  function cancelNaming() {
    naming?.abort()
    setNaming(undefined)
  }

  function cancel() {
    cancelNaming()
    run?.controller.abort()
    setRun(null)
    setPlacement(undefined)
    setRecording(null)
    cancelAnimationFrame(frame.current)
    setPreview(null)
  }

  function resetStage() {
    cancel()
    setGoal(undefined)
    setPerformers([])
    setSession({ ...session, history: [], characters: [] })
    log.clear()
    setDraft(null)
    setError("")
  }

  function edit(value: string) {
    setSession({ history: [], characters: [] })
    log.clear()
    setPlacement(undefined)
    const farm = value.trim() === farmFable
    if (!value.trim() || isFarm !== farm) setZones(farm ? [startingGate] : [])
    setGoal(undefined)
    setPerformers([])
    setText(value)
    setError("")
  }

  function choosePlace(zone: Visit["zone"]) {
    if (busy || draft) return
    setPlacement(undefined)
    if (finished) return
    setGoal(goal === zone ? undefined : zone)
    setError("")
  }

  function updateZone(id: Zone["id"], zone?: Zone) {
    if (busy || draft) return
    if (zone && overlaps(zone, zones)) {
      setPlacement({ id, conflict: true })
      return
    }
    const others = zones.filter(z => z.id !== id)
    setZones(zone ? [...others, zone] : others)
    if (!zone && goal === id) setGoal(undefined)
    setPlacement(undefined)
    setError("")
  }

  function changeDraft(next: Draft | null) {
    cancelNaming()
    setPlacement(undefined)
    setDraft(next)
    setError("")
  }

  function capture(movement: Primitive) {
    setRecording(null)
    if (movement.kind === "path") {
      if (!movement.samples.some(p => Math.hypot(p.x, p.y) >= 3)) return
      movement = { ...movement, samples: simplify(movement.samples) }
    }
    changeDraft({ original: draft?.original, movement })
  }

  function rename(name: string) {
    setDraft(current => current && { ...current, movement: { ...current.movement, name } })
    setError("")
  }

  async function suggestNames(defaultName: string, suggestions: string[]) {
    if (!draft || busy || naming) return
    const controller = new AbortController()
    const { signal } = controller
    setNaming(controller)
    setError("")
    const payload = {
      story: text.trim(),
      movement: { ...draft.movement, name: draft.movement.name.trim() || defaultName },
      avoid: [...library.map(m => m.name), ...suggestions].slice(-12),
    }
    const offline = "AI suggestions unavailable. You can still pick a name or type your own."
    try {
      const result = await Effect.runPromise(client.story.names({ payload }).pipe(Effect.result), { signal })
      if (signal.aborted) return
      if (Result.isFailure(result)) {
        setError(result.failure._tag === "StoryError" ? result.failure.message : offline)
      } else {
        setDraft(current => current && { ...current, ideas: result.success.names })
      }
    } catch {
      if (!signal.aborted) setError(offline)
    } finally {
      if (!signal.aborted) setNaming(undefined)
    }
  }

  function save(movement: Primitive) {
    if (library.some(m => m !== draft?.original && m.name.toLowerCase() === movement.name.toLowerCase())) {
      setError("Give this movement a different name.")
      return
    }
    setLibrary(draft?.original ? library.map(m => m === draft.original ? movement : m) : [...library, movement])
    changeDraft(null)
  }

  function remove(movement: Primitive) {
    setLibrary(library.filter(m => m !== movement))
    setError("")
  }

  function addPresets() {
    setLibrary([...library, ...availablePresets])
    setError("")
  }

  // A demonstration preview changes only the drawing, never the published rover pose.
  function tryMove(movement: Primitive) {
    setPlacement(undefined)
    const path = demonstration ?? trace(selected, movement)
    if (!path.every(inside)) {
      setError("This preview goes beyond the mat. Select another rover or reposition it in Rovers.")
      return
    }
    setError("")
    if (window.matchMedia("(max-width: 920px)").matches) window.scrollTo(0, 0)
    const start = performance.now()
    const tick = (now: number) => {
      const progress = Math.max(0, (now - start) * speed / 1000)
      if (progress >= path.length - 1 + speed * 0.4) {
        setPreview(null)
        return
      }
      setPreview({ path, pose: poseAt(path, Math.min(path.length - 1, progress)) })
      frame.current = requestAnimationFrame(tick)
    }
    tick(start)
  }

  async function next(actors: Rover[], current: StorySession, ongoing?: AbortController) {
    const { history: past } = current
    // A manual selection applies only to the turn started by Play or Continue.
    const target = ongoing ? undefined : goal
    const requested = ongoing ? [] : performers
    const guidance = { goal: target, performers: requested }
    const { groups, repeatsLast } = choicesFor(actors, library, past, isFarm, zones, guidance)
    if (!groups.length) {
      setRun(null)
      setError(requested.length > 1
        ? "These rovers can’t move together safely here. Change the group or teach a turn."
        : target !== undefined
        ? `No safe move toward ${landmarks[target]}. Choose another place or teach another movement.`
        : "No taught movement fits here. Choose another rover or teach a turn.")
      return
    }
    if (ongoing && repeatsLast) {
      setRun(null)
      setError("Only the last move fits here. Teach another or continue to repeat it.")
      return
    }
    const controller = ongoing ?? new AbortController()
    const { signal } = controller
    setRun({ controller })
    const choices = groups.map(group => group.map(p => p.action))
    const offered = new Set(choices.flatMap(group => group.flatMap(c => c.primitives)))
    const payload = {
      story: text.trim(), history: past, state: snapshot(actors),
      beatNumber: past.length + 1,
      cast: current.cast?.slice(0, actors.length),
      characters: current.characters.filter(c => actors.some(r => r.id === c.rover)),
      guidance,
      farm: isFarm, landmarks: isFarm ? farmLandmarks : current.landmarks, purposes: isFarm ? farmPurposes : current.purposes,
      zones: zones.map(z => ({ ...z, occupants: actors.filter(r => placeAt(r, zones) === z.id).map(r => r.id) })),
      library: library.filter(m => offered.has(m.name)), choices,
    }
    const offline = "Can’t reach the story server. You can still teach and preview movements."
    try {
      const result = await Effect.runPromise(client.story.next({ payload }).pipe(Effect.result), { signal })
      if (signal.aborted) return
      if (Result.isFailure(result)) {
        setError(result.failure._tag === "StoryError" ? result.failure.message : offline)
        setRun(null)
        return
      }
      const { actions } = result.success
      const group = groups.find(plans => plans.length === actions.length && plans.every(({ action }, i) =>
        action.rover === actions[i].rover && sameSequence(action.primitives, actions[i].primitives)))
      if (!group) {
        setError("The AI chose an unavailable turn. Try again.")
        setRun(null)
        return
      }
      const beat = {
        ...result.success, start: payload.state,
        actions: group.map(({ action: { rover, primitives, departure, visit, proximity, witnesses } }) =>
          ({ rover, primitives, departure, visit, proximity, witnesses })),
      }
      setRun({ controller, beat })
      setRovers(current => perform(current, group))
    } catch {
      if (signal.aborted) return
      setError(offline)
      setRun(null)
    }
  }

  function play() {
    if (!canPlay) return
    if (window.matchMedia("(max-width: 920px)").matches) window.scrollTo(0, 0)
    setError("")
    void next(rovers, session)
  }

  // A shared turn counts once, only after every performer arrives.
  const finishBeat = useEffectEvent(() => {
    if (!run?.beat || run.controller.signal.aborted) return
    const completed = commitTurn(session, run.beat, rovers, zones, landmarks)
    if (!completed) {
      setRun(null)
      setError("Movement interrupted. The story stopped.")
      return
    }
    log.record({
      opening: text.trim(), turn: run.beat, history: completed.history, end: snapshot(rovers),
      roleFor, landmarks, purposes, zones, goal, manual: performers.length > 0, speed, library, describe,
    })
    setGoal(undefined)
    setPerformers([])
    setSession(completed)
    if (completed.history.length < storyTurns) void next(rovers, completed, run.controller)
    else setRun(null)
  })

  useEffect(() => {
    if (!moving) finishBeat()
  }, [moving, run?.beat])

  return {
    text, isFarm, edit, roleFor, landmarks, purposes, unnamed: landmarks === unnamedPlaces, zones, placement, conflict, setPlacement, updateZone, goal, choosePlace,
    availablePresets, addPresets, reached, needsGate,
    rovers, performers, setPerformers, finished,
    library, draft, changeDraft, rename, suggestNames, naming: !!naming, save, remove, recording, setRecording, capture,
    clearError: () => setError(""),
    demonstration, preview, tryMove, history, log, run, beat, stepFor, error, moving, busy, canPlay, play, cancel, resetStage,
  }
}
