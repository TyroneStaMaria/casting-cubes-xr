import { pigCast, pigZones, type Direction } from "@casting-cubes/contracts"
import { placeAt } from "@casting-cubes/story/landmarks"
import { distance, snapshot, stopAll, type Point, type Rover } from "@casting-cubes/story/simulation"
import { Effect, Result } from "effect"
import { useEffect, useEffectEvent, useState } from "react"
import { client } from "./client"
import { dragLeg, lasso } from "./gesture"

function startingCast(): Rover[] {
  return pigCast.map((_, i) => {
    const target = i === 3 ? { x: 158, y: 306 } : { x: pigZones[i].x, y: 250 }
    return { id: i + 1, ...target, target, heading: i === 3 ? 0 : 270, status: "Idle" }
  })
}

type Gesture = { pointer: number; kind: "lasso" | "fist"; points: Point[] }
type Turn = { cue: Direction; step: "lasso" | "fist" | "moving"; hint?: string; gesture?: Gesture }
type Completed = Direction & { arrival: ReturnType<typeof snapshot>["rovers"] }

export function useDirector() {
  const [rovers, setRovers] = useState(startingCast)
  const [last, setLast] = useState<Completed>()
  const [turn, setTurn] = useState<Turn>()
  const [request, setRequest] = useState<AbortController>()
  const [error, setError] = useState("")
  const cue = turn?.cue
  const actor = cue && rovers[cue.rover - 1]
  const moving = actor?.status === "Moving"
  const finished = !!last && last.number === last.total

  async function prepare(completed = last) {
    const controller = new AbortController()
    const { signal } = controller
    setRequest(controller)
    setError("")
    const payload = {
      rovers: snapshot(rovers).rovers, session: completed?.session ?? { history: [], characters: [] },
      arrival: completed?.arrival,
    }
    const offline = "Can’t reach the story server. Check the connection and try again."
    try {
      const result = await Effect.runPromise(client.story.direct({ payload }).pipe(Effect.result), { signal })
      if (signal.aborted) return
      if (Result.isFailure(result)) {
        setError(result.failure._tag === "StoryError" ? result.failure.message : offline)
      } else {
        setTurn({ cue: result.success, step: "lasso" })
      }
    } catch {
      if (!signal.aborted) setError(offline)
    } finally {
      if (!signal.aborted) setRequest(undefined)
    }
  }

  function stop() {
    request?.abort()
    setRequest(undefined)
    setRovers(stopAll)
    if (cue) setTurn({ cue, step: "lasso" })
  }

  function reset() {
    stop()
    setRovers(startingCast())
    setTurn(undefined)
    setLast(undefined)
    setError("")
  }

  function begin(pointer: number, point: Point, right: boolean, touch: boolean) {
    if (!turn || turn.gesture || turn.step === "moving") return
    if (right && turn.step !== "fist") {
      setTurn({ ...turn, hint: "Lasso the highlighted cube first." })
      return
    }
    const kind = right || (touch && turn.step === "fist") ? "fist" : "lasso"
    setTurn({ cue: turn.cue, step: kind, gesture: { pointer, kind, points: [point] } })
  }

  function drag(pointer: number, point: Point, done = false) {
    const gesture = turn?.gesture
    if (!gesture || gesture.pointer !== pointer || !actor || !cue) return
    const { points, kind } = gesture
    if (!done) {
      if (kind === "lasso" && distance(points.at(-1)!, point) < 2) return
      const next = kind === "lasso" ? [...points, point] : [points[0], point]
      setTurn({ cue, step: kind, gesture: { ...gesture, points: next } })
      return
    }
    if (kind === "lasso") {
      const enclosed = lasso(rovers, [...points, point])
      setTurn(enclosed.length === 1 && enclosed[0] === actor ? { cue, step: "fist" }
        : { cue, step: "lasso", hint: `Draw a loop around only the ${cue.cast[actor.id - 1]}.` })
      return
    }
    const { target, issue } = dragLeg(rovers, actor, points[0], point)
    if (issue) {
      setTurn({ cue, step: "fist", hint: issue })
      return
    }
    setTurn({ cue, step: "moving" })
    setRovers(rovers.map(r => r === actor ? { ...r, target, status: "Moving" } : r))
  }

  function cancelGesture(pointer: number) {
    setTurn(current => current?.gesture?.pointer === pointer ? { ...current, gesture: undefined } : current)
  }

  // A previous arrival, merely crossing a boundary, or stopping inside it
  // cannot commit the proposed session. Only a completed user drag can.
  const finishLeg = useEffectEvent(() => {
    if (turn?.step !== "moving" || !actor || !cue) return
    if (actor.status === "Arrived" && placeAt(actor, cue.zones) === cue.goal) {
      const completed = { ...cue, arrival: snapshot(rovers).rovers }
      setLast(completed)
      setTurn(undefined)
      if (cue.number < cue.total) void prepare(completed)
    } else {
      setTurn({ cue, step: "fist", hint: actor.status === "Blocked"
        ? "Path blocked. Try another direction." : `Drag again to reach ${cue.landmarks[cue.goal]}.` })
    }
  })
  useEffect(() => {
    if (!moving) finishLeg()
  }, [moving])

  return {
    rovers, setRovers, moving, last, finished, turn, actor, loading: !!request, error,
    prepare, stop, reset, begin, drag, cancelGesture,
  }
}
