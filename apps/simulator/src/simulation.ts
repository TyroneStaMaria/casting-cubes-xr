import { farmAnimals, maxRobots, maxSteps, minRobots, type Primitive, type SimulatorState, type StoryBeat, type StoryRequest, type Visit } from "@casting-cubes/contracts"
import { crossedZones, distanceToPlace, facesPlace, placeAt, visitFor, zoneSize, type Zone } from "./landmarks"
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

export function positionZone(id: Zone["id"], { x, y }: Point): Zone {
  const halfWidth = zoneSize.width / 2
  const halfHeight = zoneSize.height / 2
  return {
    id,
    x: Math.round(Math.max(limits.x.min + halfWidth, Math.min(x, limits.x.max - halfWidth))),
    y: Math.round(Math.max(limits.y.min + halfHeight, Math.min(y, limits.y.max - halfHeight))),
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

type Choice = StoryRequest["choices"][number]

export function choicesFor(rovers: Rover[], library: Primitive[], history: StoryBeat[], farm = false,
  zones: readonly Zone[] = [], goal?: Visit["zone"]) {
  let choices: Choice[] = []
  const destinations = goal === undefined ? zones : zones.filter(z => z.id === goal)
  const latest = new Map(history.map(beat => [beat.rover, beat.visit]))
  function destination(id: number) {
    const visit = latest.get(id)
    if (visit?.relation === "approach" || visit?.relation === "face") return visit.zone
    if (farm && !visit) return farmAnimals[id - 1].home
  }
  // Two names can teach the same motion. Keep both meanings for the AI, but count them once for variety.
  const shapes = new Map(library.map(({ name, ...motion }) => [name, JSON.stringify(motion)]))
  const shape = (name: string) => shapes.get(name) ?? name

  // Each safe prefix is a possible action and the starting pose for the next step.
  function extend(rover: Rover, start: Pose, prefix: string[], crossed: readonly number[]) {
    const previous = prefix.at(-1)
    for (const movement of library) {
      if (previous && shape(movement.name) === shape(previous)) continue
      const path = planMovement(rovers, rover.id, start, movement)
      if (!path) continue
      const primitives = [...prefix, movement.name]
      const reached = crossedZones(crossed, path, destinations)
      const finish = path[path.length - 1]
      const visit = visitFor(rover, finish, reached, destinations, destination(rover.id))
      const { x, y, heading } = poseAt(path, path.length - 1)
      const end = { x: Math.round(x), y: Math.round(y), heading: Math.round(heading) % 360 }
      choices.push({ rover: rover.id, primitives, end, visit, origin: placeAt(rover, zones) })
      if (primitives.length < maxSteps) extend(rover, finish, primitives, reached)
    }
  }
  for (const rover of rovers) extend(rover, rover, [], [])

  function preferChoice(test: (choice: Choice) => boolean) {
    const preferred = choices.filter(test)
    if (preferred.length) choices = preferred
    return preferred.length > 0
  }
  const arrives = (c: Choice) => c.visit?.relation === "arrive" || c.visit?.relation === "stay"
  const travels = (c: Choice) => arrives(c) || c.visit?.relation === "pass" || c.visit?.relation === "approach"

  // A human-selected place takes priority for the next action. A longer
  // sequence can still get there even when its first step leads away.
  if (goal !== undefined) {
    choices = choices.filter(c => c.visit && c.visit.relation !== "leave")
    if (!preferChoice(arrives) && !preferChoice(c => c.visit?.relation === "pass") &&
        preferChoice(c => c.visit?.relation === "approach")) {
      const nearest = Math.min(...choices.map(c => distanceToPlace(c.end, destinations[0])))
      preferChoice(c => distanceToPlace(c.end, destinations[0]) <= nearest + 5)
    }
  }

  // In the singalong, give each available rover a verse before bringing a dancer back.
  if (farm) {
    const danced = history.slice(1 - rovers.length).map(beat => beat.rover)
    preferChoice(c => !danced.includes(c.rover))
  }

  // Apply each preference only if it leaves a safe option across the cast.
  function prefer(test: (steps: readonly string[]) => boolean) {
    return preferChoice(c => test(c.primitives.map(shape)))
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
  if (!preferChoice(travels)) preferChoice(c => !!c.visit)
  if (goal === undefined) {
    preferChoice(c => !!c.visit && c.visit.zone === destination(c.rover))
    preferChoice(c => !!c.visit && c.visit.zone !== history.at(-1)?.visit?.zone)
  }
  // Don't tack on a turn away from a place we're still approaching.
  preferChoice(c => c.visit?.relation !== "approach" || kinds.get(shape(c.primitives.at(-1)!)) !== "turn"
    || destinations.some(z => z.id === c.visit?.zone && facesPlace(c.end, z)))
  prefer(steps => steps.length > 1)
  prefer(steps => steps.every((step, i) => kinds.get(step) !== "path" || steps.indexOf(step) === i))
  // Avoid stacking turns or straight runs when we can interleave different gestures.
  prefer(steps => steps.every((step, i) =>
    i === 0 || kinds.get(step) === "path" || kinds.get(step) !== kinds.get(steps[i - 1])))
  prefer(steps => !recent.some(previous => sameSequence(steps, previous)))
  preferChoice(arrives)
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
