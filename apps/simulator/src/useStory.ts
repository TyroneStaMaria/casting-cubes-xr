import { farmAnimals, farmLandmarks, farmPurposes, storyTurns, type Primitive, type StoryBeat, type Visit } from "@casting-cubes/contracts"
import { Effect, Result } from "effect"
import { useEffect, useEffectEvent, useMemo, useRef, useState, type Dispatch, type SetStateAction } from "react"
import { client } from "./client"
import { overlaps, type Zone } from "./landmarks"
import { poseAt, simplify, trace, type Pose } from "./motion"
import { choicesFor, inside, perform, sameSequence, snapshot, type Rover } from "./simulation"
import { useStoryLog, type PlayingTurn } from "./storyLog"

type Draft = { movement: Primitive; original?: Primitive; ideas?: readonly string[] }
type Run = { controller: AbortController; number: number; beat?: PlayingTurn }
type Placement = { id: Zone["id"]; preview?: Zone; conflict?: boolean }
const unnamedPlaces = ["Place 1", "Place 2", "Place 3", "Place 4"]
export const beatsPerPlay = 3
export const farmFable = `“Who can look after the farm while I’m away?” asked Old MacDonald. “Show me how you care for each other. I’ll choose a leader at sundown.”`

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
  const [cast, setCast] = useState<readonly string[]>()
  const [places, setPlaces] = useState<{ names: readonly string[]; purposes?: readonly string[] }>()
  const landmarks = isFarm ? farmLandmarks : places?.names ?? unnamedPlaces
  const purposes = isFarm ? farmPurposes : places?.purposes
  const [zones, setZones] = useState<Zone[]>([])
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
  const [history, setHistory] = useState<StoryBeat[]>([])
  const log = useStoryLog()
  const [run, setRun] = useState<Run | null>(null)
  const [error, setError] = useState("")
  const moving = rovers.some(r => r.status === "Moving")
  const busy = moving || !!run || !!preview || !!recording
  const finished = history.length >= storyTurns
  const canPlay = !finished && !!text.trim() && !!library.length && !draft && !busy && !placement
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
    setHistory([])
    log.clear()
    setDraft(null)
    setError("")
  }

  function edit(value: string) {
    setHistory([])
    log.clear()
    setPlaces(undefined)
    setCast(undefined)
    setPlacement(undefined)
    if (!value.trim() || isFarm !== (value.trim() === farmFable)) setZones([])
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

  async function next(actors: Rover[], past: StoryBeat[], controller: AbortController, number: number) {
    const target = number === 1 ? goal : undefined
    const requested = number === 1 ? performers : []
    const { groups, repeatsLast } = choicesFor(actors, library, past, isFarm, zones, target, requested)
    if (!groups.length) {
      setRun(null)
      setError(requested.length > 1
        ? "These rovers can’t move together safely here. Change the group or teach a turn."
        : target !== undefined
        ? `No safe move toward ${landmarks[target]}. Choose another place or teach another movement.`
        : "No taught movement fits here. Choose another rover or teach a turn.")
      return
    }
    if (number > 1 && repeatsLast) {
      setRun(null)
      if (library.length > 1) setError("Only the last move fits here. Teach another or continue to repeat it.")
      return
    }
    const { signal } = controller
    setRun({ controller, number })
    const choices = groups.map(group => group.map(p => p.action))
    const offered = new Set(choices.flatMap(group => group.flatMap(c => c.primitives)))
    const payload = {
      story: text.trim(), history: past, state: snapshot(actors),
      beatNumber: past.length + 1,
      cast: cast?.slice(0, actors.length),
      farm: isFarm, landmarks: isFarm ? farmLandmarks : places?.names, purposes, zones,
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
      const { landmarks: map, cast: roles, plot, narration, actions, change, evidenceTurn, model, usage } = result.success
      const group = groups.find(plans => plans.length === actions.length && plans.every(({ action }, i) =>
        action.rover === actions[i].rover && sameSequence(action.primitives, actions[i].primitives)))
      if (!group) {
        setError("The AI chose an unavailable turn. Try again.")
        setRun(null)
        return
      }
      if (map && !isFarm && !places) setPlaces({ names: map, purposes: result.success.purposes })
      if (roles && !isFarm) setCast(roles)
      const beat = {
        narration, plot, change, evidenceTurn, model, usage, start: payload.state,
        actions: group.map(({ action: { rover, primitives, departure, visit, proximity } }) =>
          ({ rover, primitives, departure, visit, proximity })),
      }
      setRun({ controller, number, beat })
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
    void next(rovers, history, new AbortController(), 1)
  }

  // A shared turn counts once, only after every performer arrives.
  const finishBeat = useEffectEvent(() => {
    if (!run?.beat || run.controller.signal.aborted) return
    const { actions, narration, plot, change, evidenceTurn } = run.beat
    if (actions.some(action => rovers.find(r => r.id === action.rover)?.status !== "Arrived")) {
      setRun(null)
      setError("Movement interrupted. The story stopped.")
      return
    }
    const past = [...history, { actions, narration, plot, change, evidenceTurn }]
    log.record({
      opening: text.trim(), turn: run.beat, history: past, end: snapshot(rovers),
      roleFor, landmarks, purposes, zones, goal, manual: performers.length > 0, speed, library, describe,
    })
    setGoal(undefined)
    setPerformers([])
    setHistory(past)
    if (past.length < storyTurns && run.number < beatsPerPlay) void next(rovers, past, run.controller, run.number + 1)
    else setRun(null)
  })

  useEffect(() => {
    if (!moving) finishBeat()
  }, [moving, run?.beat])

  return {
    text, isFarm, edit, roleFor, landmarks, purposes, unnamed: !isFarm && !places, zones, placement, conflict, setPlacement, updateZone, goal, choosePlace,
    availablePresets, addPresets,
    rovers, performers, setPerformers, finished,
    library, draft, changeDraft, rename, suggestNames, naming: !!naming, save, remove, recording, setRecording, capture,
    clearError: () => setError(""),
    demonstration, preview, tryMove, history, log, run, beat, stepFor, error, moving, busy, canPlay, play, cancel, resetStage,
  }
}
