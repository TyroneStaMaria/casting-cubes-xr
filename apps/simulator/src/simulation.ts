import type { Action, SimulatorState, StoryInput, StoryReply } from "@casting-cubes/contracts"
import { curve, linear, poseAt, spin, trace, type MetaAction, type Pose } from "./motion"

// Simple Position ID mat, in the same dots as the Unity Playground scene.
export const mat = { x: 98, y: 142, width: 304, height: 216, margin: 22 }
export const limits = {
  x: { min: mat.x + mat.margin, max: mat.x + mat.width - mat.margin },
  y: { min: mat.y + mat.margin, max: mat.y + mat.height - mat.margin },
}

export type Point = { x: number; y: number }
export type Rover = SimulatorState["rovers"][number] & {
  id: 1 | 2
  target: Point
  motion?: { path: Pose[]; progress: number }
}

export function snapshot(rovers: Rover[]): SimulatorState {
  return {
    mat,
    rovers: rovers.map(({ id, x, y, heading, status }) => ({
      id, x: Math.round(x), y: Math.round(y), heading: Math.round(heading) % 360, status,
    })),
  }
}

export function initialRovers(): Rover[] {
  return [
    { id: 1, x: 219, y: 298, heading: 270, status: "Idle", target: { x: 174, y: 205 } },
    { id: 2, x: 281, y: 298, heading: 270, status: "Idle", target: { x: 326, y: 205 } },
  ]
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

function inside({ x, y }: Point) {
  return x >= limits.x.min && x <= limits.x.max && y >= limits.y.min && y <= limits.y.max
}

export function onMat(point: Point) {
  return Number.isInteger(point.x) && Number.isInteger(point.y) && inside(point)
}

// Approximate each cube by its turning circle, including the corners.
const clearance = 33
export function occupied(rovers: Rover[], id: number, point: Point) {
  return rovers.some(other => other.id !== id && distance(point, other) < clearance)
}

export function humanMoves(before: Rover[], rovers: Rover[]): StoryInput["moves"] {
  return before.flatMap(start => {
    const rover = rovers.find(r => r.id === start.id)!
    const from = { x: Math.round(start.x), y: Math.round(start.y) }
    const to = { x: Math.round(rover.x), y: Math.round(rover.y) }
    return distance(from, to) ? [{ rover: rover.id, from, to }] : []
  })
}

const center = { x: mat.x + mat.width / 2, y: mat.y + mat.height / 2 }
const turnBy = (degrees: number) => (degrees + 540) % 360 - 180

// Plan from the actor's current pose. Relative actions never move the partner implicitly.
function primitives(action: Action, rover: Rover, other: Pose, sharedGap: boolean): MetaAction[] | null {
  const bearing = heading(rover, other)
  const face = spin(turnBy(bearing - rover.heading))
  const inward = heading(rover, center)
  const side = turnBy(inward - bearing) < 0 ? 1 : -1
  const gap = distance(rover, other)
  const room = Math.max(0, gap - clearance - 2) / (sharedGap ? 2 : 1)

  function goTo(point: Point) {
    const dots = distance(rover, point)
    return dots < 0.01 ? [] : [spin(turnBy(heading(rover, point) - rover.heading)), linear(Math.min(45, dots))]
  }

  switch (action) {
    case "straight": return [linear(45, 0.75)]
    case "run": return [linear(80)]
    case "turn": return [spin(90)]
    case "spin": return [spin(360)]
    case "curve": return [curve(32, turnBy(inward - rover.heading) < 0 ? -90 : 90)]
    case "meander": return [curve(20, 50), curve(20, -100), curve(20, 50)]
    case "face": return [face]
    case "approach": return [face, linear(Math.min(45, room), 0.75)]
    case "retreat": return [face, linear(-45)]
    case "chase": return [face, linear(Math.min(80, room), 0.9)]
    case "follow": {
      const angle = other.heading * Math.PI / 180
      const behind = { x: other.x - 48 * Math.cos(angle), y: other.y - 48 * Math.sin(angle) }
      return goTo(behind)
    }
    case "avoid": return [spin(turnBy(bearing - side * 90 - rover.heading)), curve(40, -side * 60)]
    case "examine":
    case "encircle": {
      // Turn tangent to the orbit, then turn back to look at the partner.
      const edge = Math.min(other.x - limits.x.min, limits.x.max - other.x,
        other.y - limits.y.min, limits.y.max - other.y)
      const radius = action === "examine" ? 44 : Math.min(48, edge - 1)
      if (radius < clearance + 1) return null
      return [face, linear(gap - radius), spin(-side * 90),
        curve(radius, side * (action === "examine" ? 45 : 360)), spin(side * 90)]
    }
    case "left": return goTo({ x: limits.x.min, y: rover.y })
    case "right": return goTo({ x: limits.x.max, y: rover.y })
    case "up": return goTo({ x: rover.x, y: limits.y.min })
    case "down": return goTo({ x: rover.x, y: limits.y.max })
    case "center": return goTo(center)
  }
}

function finish(rover: Rover, status: Rover["status"]): Rover {
  if (!rover.motion) return { ...rover, status }
  return { ...rover, status, motion: undefined, target: bounded(rover.x, rover.y) }
}

export function stopAll(rovers: Rover[]) {
  return rovers.map(r => r.status === "Moving" ? finish(r, "Stopped") : r)
}

export function actOut(rovers: Rover[], moves: StoryReply["moves"]): Rover[] {
  if (rovers.some(r => r.status === "Moving")) return rovers
  const actions = rovers.map(r => moves.find(m => m.rover === r.id)?.action)
  const sharedGap = actions.every(a => a === "approach" || a === "chase")
  const paths = rovers.map((r, i) => {
    const action = actions[i]
    if (!action) return
    const steps = primitives(action, r, rovers[1 - i], sharedGap)
    return steps && trace(r, steps)
  })
  return rovers.map((rover, i) => {
    let path = paths[i]
    if (path === undefined) return rover
    const action = actions[i]
    // Pursuit aims at the partner's planned pose for this beat.
    const partnerEnd = paths[1 - i]?.at(-1)
    if ((action === "follow" || action === "chase") && partnerEnd && !sharedGap) {
      path = trace(rover, primitives(action, rover, partnerEnd, false)!)
    }
    if (!path || (!partnerEnd && occupied(rovers, rover.id, path[path.length - 1]))) {
      return { ...rover, status: "Blocked", target: bounded(rover.x, rover.y) }
    }
    const end = path[path.length - 1]
    return { ...rover, target: bounded(end.x, end.y), status: "Moving", motion: { path, progress: 0 } }
  })
}

function step(rover: Rover, dots: number): Rover {
  if (rover.motion) {
    const { path, progress } = rover.motion
    const end = Math.min(path.length - 1, progress + dots)
    const moved = { ...rover, ...poseAt(path, end) }
    return end === path.length - 1 ? finish(moved, "Arrived") : { ...moved, motion: { path, progress: end } }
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
  // Advance both actors at most one dot at a time, even on a slow frame.
  for (let budget = speed * seconds; budget > 0; budget -= 1) {
    for (const [index, rover] of next.entries()) {
      if (rover.status !== "Moving") continue
      const moved = step(rover, Math.min(1, budget))
      next[index] = !inside(moved) || occupied(next, rover.id, moved) ? finish(rover, "Blocked") : moved
    }
  }
  return next
}
