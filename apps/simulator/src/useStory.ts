import {
  farmAnimals, farmGate, farmLandmarks, farmPurposes, gateProgress, storyTurns, type Primitive, type Visit,
} from "@casting-cubes/contracts"
import { Effect, Result } from "effect"
import { useEffect, useEffectEvent, useMemo, useRef, useState, type Dispatch, type SetStateAction } from "react"
import { client } from "./client"
import { straighten } from "./gesture"
import { overlaps, type Zone } from "@casting-cubes/story/landmarks"
import { poseAt, simplify, trace, type Pose } from "@casting-cubes/story/motion"
import { planTurn } from "@casting-cubes/story/planTurn"
import { inside, mat, perform, positionZone, snapshot, type Rover } from "@casting-cubes/story/simulation"
import { useStoryLog, type PlayingTurn } from "./storyLog"
import { commitTurn, type StorySession } from "@casting-cubes/story/storyMemory"

type Draft = { movement: Primitive; original?: Primitive; ideas?: readonly string[] }
type Plan = { beat: PlayingTurn; group: Parameters<typeof perform>[1]; repeatsLast: boolean }
type Turn =
  | { phase: "stopped" }
  | { phase: "loading" }
  | { phase: "ready"; plan: Plan }
  | { phase: "playing"; beat: PlayingTurn }
  | { phase: "error"; message: string }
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

// Adding a preset keeps the original object. Saving an edit creates a new movement.
export function taughtMovements(library: Primitive[]) {
  return library.filter(movement => !presets.includes(movement))
}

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

export function useStory(rovers: Rover[], setRovers: Dispatch<SetStateAction<Rover[]>>, selected: Rover, speed: number, active: boolean) {
  const [text, setText] = useState(farmFable)
  const isFarm = text.trim() === farmFable
  const [session, setSession] = useState<StorySession>({ history: [], characters: [] })
  const { history } = session
  const [turn, setTurn] = useState<Turn | null>(null)
  const request = useRef<AbortController | null>(null)
  const playing = turn?.phase === "playing" ? turn.beat : undefined
  const ready = turn?.phase === "ready" ? turn.plan : undefined
  const stopped = turn?.phase === "stopped"
  const turnError = turn?.phase === "error" ? turn.message : undefined
  // Show the cast while reading ahead. Stop discards proposed names with the cue.
  const proposed = playing ?? ready?.beat
  const cast = proposed?.cast ?? session.cast
  const landmarks = isFarm ? farmLandmarks : proposed?.landmarks ?? session.landmarks ?? unnamedPlaces
  const purposes = isFarm ? farmPurposes : proposed?.purposes ?? session.purposes
  const [zones, setZones] = useState<Zone[]>([startingGate])
  const needsGate = isFarm && !zones.some(z => z.id === farmGate)
  const reached = isFarm ? gateProgress(rovers, history).arrived.length : 0
  const [placement, setPlacement] = useState<Placement>()
  const conflict = placement?.conflict || (placement?.preview && overlaps(placement.preview, zones))
  const [goal, setGoal] = useState<Visit["zone"]>()
  const [performers, setPerformersState] = useState<number[]>([])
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
  const busy = moving || !!playing || !!preview || !!recording
  const finished = history.length >= storyTurns
  const canCue = active && !finished && !!text.trim() && !!library.length && !draft && !busy && !placement && !needsGate
  const pending = canCue && turn === null
  const loading = pending || (canCue && turn?.phase === "loading")
  const beat = playing ?? history.at(-1)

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

  function discardTurn(pause = false) {
    request.current?.abort()
    request.current = null
    setTurn(pause ? { phase: "stopped" } : null)
    setError("")
  }

  function setPerformers(ids: number[]) {
    discardTurn()
    setPerformersState(ids)
  }

  function cancel(pause = false) {
    cancelNaming()
    discardTurn(pause)
    setPlacement(undefined)
    setRecording(null)
    cancelAnimationFrame(frame.current)
    setPreview(null)
  }

  function resetStage() {
    cancel()
    setGoal(undefined)
    setPerformersState([])
    setSession({ ...session, history: [], characters: [] })
    log.clear()
    setDraft(null)
  }

  function edit(value: string) {
    discardTurn()
    setSession({ history: [], characters: [] })
    log.clear()
    setPlacement(undefined)
    const farm = value.trim() === farmFable
    if (!value.trim() || isFarm !== farm) setZones(farm ? [startingGate] : [])
    setGoal(undefined)
    setPerformersState([])
    setText(value)
  }

  function choosePlace(zone: Visit["zone"]) {
    if (busy || draft) return
    setPlacement(undefined)
    if (finished) return
    discardTurn()
    setGoal(goal === zone ? undefined : zone)
  }

  function updateZone(id: Zone["id"], zone?: Zone) {
    if (busy || draft) return
    if (zone && overlaps(zone, zones)) {
      setPlacement({ id, conflict: true })
      return
    }
    discardTurn()
    const others = zones.filter(z => z.id !== id)
    setZones(zone ? [...others, zone] : others)
    if (!zone && goal === id) setGoal(undefined)
    setPlacement(undefined)
  }

  function changeDraft(next: Draft | null) {
    setError("")
    cancelNaming()
    setPlacement(undefined)
    setDraft(next)
  }

  function capture(movement: Primitive) {
    setRecording(null)
    if (movement.kind === "path") {
      if (!movement.samples.some(p => Math.hypot(p.x, p.y) >= 3)) return
      movement = { ...movement, samples: simplify(straighten(movement.samples)) }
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
    discardTurn()
    setLibrary(draft?.original ? library.map(m => m === draft.original ? movement : m) : [...library, movement])
    changeDraft(null)
  }

  function remove(movement: Primitive) {
    discardTurn()
    setLibrary(library.filter(m => m !== movement))
  }

  function addPresets() {
    discardTurn()
    setLibrary([...library, ...availablePresets])
  }

  // A demonstration preview changes only the drawing, never the published rover pose.
  function tryMove(movement: Primitive) {
    setError("")
    setPlacement(undefined)
    const path = demonstration ?? trace(selected, movement)
    if (!path.every(inside)) {
      setError("This preview goes beyond the mat. Select another rover or reposition it in Rovers.")
      return
    }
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

  function failTurn(message: string) {
    setTurn({ phase: "error", message })
  }

  const prepare = useEffectEvent(async () => {
    if (!pending || request.current) return
    const { payload, resolve } = planTurn(rovers, session, {
      story: text.trim(), farm: isFarm, zones, library,
    }, { goal, performers })
    if (!payload.choices.length) {
      failTurn(performers.length > 1
        ? "These rovers can’t move together safely here. Change the group or teach a turn."
        : goal !== undefined
        ? `No safe move toward ${landmarks[goal]}. Choose another place or teach another movement.`
        : "No taught movement fits here. Choose another rover or teach a turn.")
      return
    }
    const controller = new AbortController()
    request.current = controller
    const { signal } = controller
    setTurn({ phase: "loading" })
    const offline = "Can’t reach the story server. You can still teach and preview movements."
    try {
      const result = await Effect.runPromise(client.story.next({ payload }).pipe(Effect.result), { signal })
      if (signal.aborted) return
      if (Result.isFailure(result)) {
        failTurn(result.failure._tag === "StoryError" ? result.failure.message : offline)
        return
      }
      const plan = resolve(result.success)
      if (!plan) {
        failTurn("The AI chose an unavailable turn. Try again.")
        return
      }
      setTurn({ phase: "ready", plan })
    } catch {
      if (!signal.aborted) failTurn(offline)
    } finally {
      if (request.current === controller) request.current = null
    }
  })

  // Let edits settle before requesting a cue. Stop and failures wait for the reader.
  useEffect(() => {
    if (!pending) return
    const timer = window.setTimeout(() => void prepare(), 500)
    return () => window.clearTimeout(timer)
  }, [pending, text, library, zones, performers, goal, rovers, session])

  function play() {
    if (!canCue || !ready || request.current) return
    if (window.matchMedia("(max-width: 920px)").matches) window.scrollTo(0, 0)
    setError("")
    setTurn({ phase: "playing", beat: ready.beat })
    setRovers(current => perform(current, ready.group))
  }

  // A shared turn counts once, only after every performer arrives.
  const finishBeat = useEffectEvent(() => {
    if (!playing) return
    const completed = commitTurn(session, playing, rovers, zones, landmarks)
    if (!completed) {
      failTurn("Movement interrupted. The story stopped.")
      return
    }
    log.record({
      opening: text.trim(), turn: playing, history: completed.history, end: snapshot(rovers),
      roleFor, landmarks, purposes, zones, goal, manual: performers.length > 0, speed, library, describe,
    })
    setGoal(undefined)
    setPerformersState([])
    setSession(completed)
    setTurn(null)
  })

  useEffect(() => {
    if (!moving) finishBeat()
  }, [moving, playing])

  return {
    text, isFarm, edit, roleFor, landmarks, purposes, unnamed: landmarks === unnamedPlaces, zones, placement, conflict, setPlacement, updateZone, goal, choosePlace,
    availablePresets, addPresets, reached, needsGate,
    rovers, performers, setPerformers, finished,
    library, draft, changeDraft, rename, suggestNames, naming: !!naming, save, remove, recording, setRecording, capture,
    demonstration, preview, tryMove, history, log, playing, loading, ready: canCue ? ready : undefined, beat, stepFor,
    error, turnError, stopped, moving, busy, canCue, play, retry: discardTurn, cancel, resetStage,
  }
}
