import { maxRobots, maxSteps, minRobots, type Primitive, type SimulatorState, type StoryBeat, type StoryRequest } from "@casting-cubes/contracts"
import { poseAt, trace, type Pose } from "./motion"
import { clearance, routeAround } from "./routing"

// Simple Position ID mat, in the same dots as the Unity Playground scene.
export const mat = { x: 98, y: 142, width: 304, height: 216, margin: 22 }
export const limits = {
  x: { min: mat.x + mat.margin, max: mat.x + mat.width - mat.margin },
  y: { min: mat.y + mat.margin, max: mat.y + mat.height - mat.margin },
}

export type Point = { x: number; y: number }
export type Rover = SimulatorState["rovers"][number] & {
  target: Point
  motion?: { path: Pose[]; progress: number; ends: number[] }
}

export function snapshot(rovers: Rover[]): SimulatorState {
  return {
    mat,
    rovers: rovers.map(({ id, x, y, heading, status }) => ({
      id, x: Math.round(x), y: Math.round(y), heading: Math.round(heading) % 360, status,
    })),
  }
}

// More than two clearances apart, so an existing rover can occupy at most one spot.
const starts = [
  { x: 215, y: 298 }, { x: 285, y: 298 },
  { x: 150, y: 250 }, { x: 350, y: 250 },
  { x: 215, y: 202 }, { x: 285, y: 202 },
]

export function resizeRovers(rovers: Rover[], count: number): Rover[] {
  if (!Number.isInteger(count) || count < minRobots || count > maxRobots) return rovers
  const next = rovers.slice(0, count)
  while (next.length < count) {
    const id = next.length + 1
    const { x, y } = starts.find(point => !occupied(next, id, point))!
    const target = id === 1 ? { x: 174, y: 205 } : id === 2 ? { x: 326, y: 205 } : { x, y: y - 35 }
    next.push({ id, x, y, heading: 270, status: "Idle", target })
  }
  return next
}

export function distance(a: Point, b: Point) {
  return Math.hypot(a.x - b.x, a.y - b.y)
}

// Mat headings increase clockwise, with zero pointing to the right.
function heading(from: Point, to: Point) {
  const angle = Math.atan2(to.y - from.y, to.x - from.x) * 180 / Math.PI
  return (angle + 360) % 360
}

export function bounded(x: number, y: number): Point {
  return {
    x: Math.round(Math.max(limits.x.min, Math.min(x, limits.x.max))),
    y: Math.round(Math.max(limits.y.min, Math.min(y, limits.y.max))),
  }
}

export function inside({ x, y }: Point) {
  return x >= limits.x.min && x <= limits.x.max && y >= limits.y.min && y <= limits.y.max
}

export function onMat(point: Point) {
  return Number.isInteger(point.x) && Number.isInteger(point.y) && inside(point)
}

// Approximate each cube by its turning circle, including the corners.
export function occupied(rovers: Rover[], id: number, point: Point) {
  return rovers.some(other => other.id !== id && distance(point, other) < clearance)
}

function finish(rover: Rover, status: Rover["status"]): Rover {
  if (!rover.motion) return { ...rover, status }
  return { ...rover, status, motion: undefined, target: bounded(rover.x, rover.y) }
}

export function stopAll(rovers: Rover[]) {
  return rovers.map(r => r.status === "Moving" ? finish(r, "Stopped") : r)
}

// Only story choices and playback adapt the demonstration to other rovers.
function planMovement(rovers: Rover[], id: number, start: Pose, movement: Primitive) {
  const obstacles = rovers.filter(other => other.id !== id)
  return routeAround(trace(start, movement), obstacles, inside, movement.kind === "move" && movement.dots < 0)
}

export function sameSequence(a: readonly string[], b: readonly string[]) {
  return a.length === b.length && a.every((name, i) => name === b[i])
}

export function choicesFor(rovers: Rover[], library: Primitive[], history: StoryBeat[], takeTurns = false) {
  let choices: StoryRequest["choices"][number][] = []
  // Two names can teach the same motion. Keep both meanings for the AI, but count them once for variety.
  const shapes = new Map(library.map(({ name, ...motion }) => [name, JSON.stringify(motion)]))
  const shape = (name: string) => shapes.get(name) ?? name

  // Each safe prefix is a possible action and the starting pose for the next step.
  function extend(rover: Rover, start: Pose, prefix: string[]) {
    const previous = prefix.at(-1)
    for (const movement of library) {
      if (previous && shape(movement.name) === shape(previous)) continue
      const path = planMovement(rovers, rover.id, start, movement)
      if (!path) continue
      const primitives = [...prefix, movement.name]
      const { x, y, heading } = poseAt(path, path.length - 1)
      const end = { x: Math.round(x), y: Math.round(y), heading: Math.round(heading) % 360 }
      choices.push({ rover: rover.id, primitives, end })
      if (primitives.length < maxSteps) extend(rover, path[path.length - 1], primitives)
    }
  }
  for (const rover of rovers) extend(rover, rover, [])

  // In the singalong, give each available rover a verse before bringing a dancer back.
  if (takeTurns) {
    const danced = history.slice(1 - rovers.length).map(beat => beat.rover)
    const waiting = choices.filter(c => !danced.includes(c.rover))
    if (waiting.length) choices = waiting
  }

  // Apply each preference only if it leaves a safe option across the cast.
  function prefer(test: (steps: readonly string[]) => boolean) {
    const preferred = choices.filter(c => test(c.primitives.map(shape)))
    if (preferred.length) choices = preferred
    return preferred.length > 0
  }
  const kinds = new Map(library.map(m => [shape(m.name), m.kind]))
  const recent = history.slice(-3).map(beat => beat.primitives.map(shape))
  const last = recent.at(-1) ?? []
  const hasNewAction = prefer(steps => !sameSequence(steps, last))
  // Give a fresh drawing a turn even when it only fits as a solo movement.
  const used = recent.flat()
  const preferDrawing = (except: string[]) =>
    prefer(steps => steps.some(step => kinds.get(step) === "path" && !except.includes(step)))
  if (!preferDrawing(used)) preferDrawing(last)
  prefer(steps => steps.length > 1)
  prefer(steps => steps.every((step, i) => kinds.get(step) !== "path" || steps.indexOf(step) === i))
  // Avoid stacking turns or straight runs when we can interleave different gestures.
  prefer(steps => steps.every((step, i) =>
    i === 0 || kinds.get(step) === "path" || kinds.get(step) !== kinds.get(steps[i - 1])))
  prefer(steps => !recent.some(previous => sameSequence(steps, previous)))
  prefer(steps => steps.every(step => kinds.get(step) !== "path" || !last.includes(step)))
  prefer(steps => steps[0] !== last.at(-1))
  // A longer sequence can still repeat the previous pair of steps.
  prefer(steps => steps.every((step, i) =>
    i === 0 || !last.some((prev, j) => prev === steps[i - 1] && last[j + 1] === step)))
  prefer(steps => steps.some(step => !used.includes(step)))
  if (recent.at(-2)?.length === last.length) prefer(steps => steps.length !== last.length)

  // Keep the model's menu short while sampling across actors and starting moves.
  const limit = 24
  const menu = choices.length <= limit ? choices
    : Array.from({ length: limit }, (_, i) => choices[Math.floor(i * choices.length / limit)])
  return { choices: menu, repeatsLast: !hasNewAction }
}

export function perform(rovers: Rover[], id: number, movements: Primitive[]): Rover[] {
  if (rovers.some(r => r.status === "Moving")) return rovers
  return rovers.map(rover => {
    if (rover.id !== id) return rover
    let path: Pose[] = [rover]
    const ends: number[] = []
    for (const movement of movements) {
      const segment = planMovement(rovers, id, path[path.length - 1], movement)
      if (!segment) return { ...rover, status: "Blocked" }
      path = path.concat(segment.slice(1))
      ends.push(path.length - 1)
    }
    const end = path[path.length - 1]
    return { ...rover, target: bounded(end.x, end.y), status: "Moving", motion: { path, progress: 0, ends } }
  })
}

function step(rover: Rover, dots: number): Rover {
  if (rover.motion) {
    const { path, progress } = rover.motion
    const end = Math.min(path.length - 1, progress + dots)
    const moved = { ...rover, ...poseAt(path, end) }
    return end === path.length - 1 ? finish(moved, "Arrived") : { ...moved, motion: { ...rover.motion, progress: end } }
  }

  const { x, y, target } = rover
  const remaining = distance(rover, target)
  const fraction = remaining === 0 ? 1 : Math.min(1, dots / remaining)
  return {
    ...rover,
    x: x + (target.x - x) * fraction,
    y: y + (target.y - y) * fraction,
    heading: heading(rover, target),
    status: fraction === 1 ? "Arrived" : "Moving",
  }
}

export function advance(rovers: Rover[], seconds: number, speed: number) {
  const next = [...rovers]
  // Advance every actor at most one dot at a time, even on a slow frame.
  for (let budget = speed * seconds; budget > 0; budget -= 1) {
    for (const [index, rover] of next.entries()) {
      if (rover.status !== "Moving") continue
      const moved = step(rover, Math.min(1, budget))
      if (!inside(moved) || occupied(next, rover.id, moved)) {
        next[index] = finish(rover, "Blocked")
        if (rover.motion) return stopAll(next)
      } else next[index] = moved
    }
  }
  return next
}
