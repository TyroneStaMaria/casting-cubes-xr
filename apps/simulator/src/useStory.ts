import { farmLandmarks, type Primitive, type StoryBeat, type Visit } from "@casting-cubes/contracts"
import { Effect, Result } from "effect"
import { useEffect, useEffectEvent, useMemo, useRef, useState, type Dispatch, type SetStateAction } from "react"
import { client } from "./client"
import { overlaps, type Zone } from "./landmarks"
import { poseAt, simplify, trace, type Pose } from "./motion"
import { choicesFor, inside, perform, sameSequence, snapshot, type Rover } from "./simulation"

type Draft = { movement: Primitive; original?: Primitive }
type Run = { controller: AbortController; number: number; beat?: StoryBeat }
type Placement = { id: Zone["id"]; preview?: Zone; conflict?: boolean }
const unnamedPlaces = ["Place 1", "Place 2", "Place 3", "Place 4"]
export const beatsPerPlay = 3
export const farmRhyme = `Old MacDonald had a farm,
E-I-E-I-O!
And on that farm the animals
Put on a dancing show!`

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
  const [text, setText] = useState(farmRhyme)
  const isFarm = text.trim() === farmRhyme
  const [places, setPlaces] = useState<readonly string[]>()
  const landmarks = isFarm ? farmLandmarks : places ?? unnamedPlaces
  const [zones, setZones] = useState<Zone[]>([])
  const [placement, setPlacement] = useState<Placement>()
  const conflict = placement?.conflict || (placement?.preview && overlaps(placement.preview, zones))
  const [goal, setGoal] = useState<Visit["zone"]>()
  const [library, setLibrary] = useState<Primitive[]>([])
  const [draft, setDraft] = useState<Draft | null>(null)
  const [recording, setRecording] = useState<Primitive | null>(null)
  const [preview, setPreview] = useState<{ pose: Pose; path: Pose[] } | null>(null)
  const movement = recording ?? draft?.movement
  const demonstration = useMemo(() => movement && trace(selected, movement), [selected, movement])
  const frame = useRef(0)
  const [history, setHistory] = useState<StoryBeat[]>([])
  const [run, setRun] = useState<Run | null>(null)
  const [error, setError] = useState("")
  const moving = rovers.some(r => r.status === "Moving")
  const busy = moving || !!run || !!preview || !!recording
  const canPlay = !!text.trim() && !!library.length && !draft && !busy && !placement
  const beat = run?.beat ?? history.at(-1)
  const motion = rovers.find(r => r.motion)?.motion
  const step = motion?.ends.findIndex(end => motion.progress < end)

  function cancel() {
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
    setHistory([])
    setDraft(null)
    setError("")
  }

  function edit(value: string) {
    setHistory([])
    setPlaces(undefined)
    setPlacement(undefined)
    if (!value.trim() || isFarm !== (value.trim() === farmRhyme)) setZones([])
    setGoal(undefined)
    setText(value)
    setError("")
  }

  function choosePlace(zone: Visit["zone"]) {
    if (busy || draft) return
    setPlacement(undefined)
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
    changeDraft({ ...draft, movement })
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
    const { choices, repeatsLast } = choicesFor(actors, library, past, isFarm, zones, target)
    if (!choices.length) {
      setRun(null)
      setError(target !== undefined
        ? `No safe move toward ${landmarks[target]}. Choose another place or teach another movement.`
        : "No taught movement fits here. Teach a turn or reposition a rover.")
      return
    }
    if (number > 1 && repeatsLast) {
      setRun(null)
      if (library.length > 1) setError("Only the last move fits here. Teach another or continue to repeat it.")
      return
    }
    const { signal } = controller
    setRun({ controller, number })
    const offered = new Set(choices.flatMap(c => c.primitives))
    const payload = {
      story: text.trim(), history: past.slice(-8), state: snapshot(actors),
      beatNumber: past.length + 1,
      farm: isFarm, landmarks: isFarm ? farmLandmarks : places,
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
      const { landmarks: map, ...action } = result.success
      const choice = choices.find(c => c.rover === action.rover && sameSequence(c.primitives, action.primitives))
      if (!choice) {
        setError("The AI chose an unavailable sequence. Try again.")
        setRun(null)
        return
      }
      if (map && !isFarm && !places) setPlaces(map)
      const beat = { ...action, visit: choice.visit }
      const movements = beat.primitives.map(name => library.find(m => m.name === name)!)
      setRun({ controller, number, beat })
      setRovers(current => perform(current, beat.rover, movements))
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

  // Only completed actions become story history. Recompute the next choices from the actual poses.
  const finishBeat = useEffectEvent(() => {
    if (!run?.beat || run.controller.signal.aborted) return
    const { beat } = run
    if (rovers.find(r => r.id === beat.rover)?.status !== "Arrived") {
      setRun(null)
      setError("Movement interrupted. The story stopped.")
      return
    }
    const past = [...history, beat]
    setGoal(undefined)
    setHistory(past)
    if (run.number < beatsPerPlay) void next(rovers, past, run.controller, run.number + 1)
    else setRun(null)
  })

  useEffect(() => {
    if (!moving) finishBeat()
  }, [moving, run?.beat])

  return {
    text, isFarm, edit, landmarks, unnamed: !isFarm && !places, zones, placement, conflict, setPlacement, updateZone, goal, choosePlace,
    library, draft, changeDraft, save, remove, recording, setRecording, capture,
    clearError: () => setError(""),
    demonstration, preview, tryMove, history, run, beat, step, error, moving, busy, canPlay, play, cancel, resetStage,
  }
}
