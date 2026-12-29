import { maxSamples, type Primitive, type Sample } from "@casting-cubes/contracts"

export type Pose = { x: number; y: number; heading: number }
export const defaultSpeed = 80
const rad = Math.PI / 180

export function addSample(points: readonly Sample[], point: Sample) {
  const last = points.at(-1)!
  const moved = point.x !== last.x || point.y !== last.y
  const held = point.ms - last.ms > 150
  if (!moved && !held) return points
  const samples = [...points]
  // A stationary pointer emits no events. Keep the end of the hold before it moves.
  if (moved && held) samples.push({ ...last, ms: point.ms - 16 })
  samples.push(point)
  return samples
}

// Keep the points that best describe both the shape and the timing of a drag.
// A pause on a straight line matters just as much as a bend.
export function simplify(points: readonly Sample[], limit = maxSamples) {
  const kept = [0, points.length - 1]
  while (kept.length < limit) {
    let error = 1.5
    let split = 0
    let at = 0
    for (let j = 1; j < kept.length; j++) {
      const a = points[kept[j - 1]]
      const b = points[kept[j]]
      for (let i = kept[j - 1] + 1; i < kept[j]; i++) {
        const p = points[i]
        const t = b.ms === a.ms ? (i - kept[j - 1]) / (kept[j] - kept[j - 1]) : (p.ms - a.ms) / (b.ms - a.ms)
        const deviation = Math.hypot(p.x - a.x - (b.x - a.x) * t, p.y - a.y - (b.y - a.y) * t)
        if (deviation > error) {
          error = deviation
          split = i
          at = j
        }
      }
    }
    if (!split) break
    kept.splice(at, 0, split)
  }
  return kept.map(i => points[i])
}

function direction(heading: number) {
  const cos = Math.cos(heading * rad)
  const sin = Math.sin(heading * rad)
  // Keep cardinal travel exactly parallel to the mat boundary.
  return heading % 90 === 0 ? { cos: Math.round(cos), sin: Math.round(sin) } : { cos, sin }
}

// Store a demonstration in the rover's frame so either actor can use it anywhere.
export function localOffset(heading: number, dx: number, dy: number) {
  const { cos, sin } = direction(heading)
  return { x: Math.round(dx * cos + dy * sin), y: Math.round(dy * cos - dx * sin) }
}

export function signedTurn(degrees: number) {
  return ((degrees % 360 + 540) % 360) - 180
}

// One pose per dot of the speed budget, including travel at the edge during a turn.
// Interpolate unwrapped headings so a full revolution survives playback.
function trajectory({ x, y, heading }: Pose) {
  const path: Pose[] = [{ x, y, heading }]

  function append(x: number, y: number, degrees: number, duration: number) {
    const from = path[path.length - 1]
    const count = Math.ceil(duration)
    for (let i = 1; i <= count; i++) {
      const t = i / count
      path.push({
        x: i === count ? x : from.x + (x - from.x) * t,
        y: i === count ? y : from.y + (y - from.y) * t,
        heading: from.heading + degrees * t,
      })
    }
  }

  function turn(degrees: number) {
    const { x, y } = path[path.length - 1]
    append(x, y, degrees, Math.abs(degrees) * rad * 16)
  }

  function travel(x: number, y: number, duration: number, reverse = false) {
    const from = path[path.length - 1]
    const dots = Math.hypot(x - from.x, y - from.y)
    const bearing = Math.atan2(y - from.y, x - from.x) / rad + (reverse ? 180 : 0)
    let angle = dots ? signedTurn(bearing - from.heading) : 0
    if (Math.abs(angle) > 35) {
      turn(angle)
      angle = 0
    }
    append(x, y, angle, Math.max(dots, duration))
  }

  return { path, append, turn, travel }
}

export function trace({ x, y, heading }: Pose, movement: Primitive) {
  const { path, append, turn, travel } = trajectory({ x, y, heading })
  const { cos, sin } = direction(heading)
  if (movement.kind === "turn") {
    turn(movement.degrees)
  } else if (movement.kind === "move") {
    const dots = movement.dots
    append(x + dots * cos, y + dots * sin, 0, Math.abs(dots))
  } else if (movement.members?.length) {
    // Match the XR preview. Give every member the same time to face the
    // displacement (up to a half turn), then translate in formation.
    const offset = movement.samples[1]
    append(x, y, signedTurn(Math.atan2(offset.y, offset.x) / rad - heading), Math.PI * 16)
    append(x + offset.x, y + offset.y, 0, Math.hypot(offset.x, offset.y))
  } else {
    const { samples } = movement
    for (let i = 1; i < samples.length; i++) {
      const a = samples[i - 1]
      const b = samples[i]
      travel(x + b.x * cos - b.y * sin, y + b.x * sin + b.y * cos, (b.ms - a.ms) * defaultSpeed / 1000)
    }
  }
  return path
}

// Rejoin the demonstration facing the original direction. Keep pauses at the
// same fraction of the journey even when the route takes longer.
export function traceDetour(original: Pose[], points: { x: number; y: number }[], reverse: boolean) {
  const { path, turn, travel } = trajectory(original[0])
  const pauses: number[] = []
  let duration = 0
  let distance = 0
  for (let i = 1; i < original.length; i++) {
    const a = original[i - 1]
    const b = original[i]
    if (a.x !== b.x || a.y !== b.y) {
      duration++
      distance += Math.hypot(b.x - a.x, b.y - a.y)
    } else if (a.heading === b.heading) pauses.push(distance)
  }
  const lengths = points.slice(1).map((p, i) => Math.hypot(p.x - points[i].x, p.y - points[i].y))
  const total = lengths.reduce((a, b) => a + b, 0)
  for (let i = 0; i < lengths.length; i++) {
    const { x, y } = points[i + 1]
    travel(x, y, duration * lengths[i] / total, reverse)
  }
  turn(signedTurn(original.at(-1)!.heading - path.at(-1)!.heading))
  if (!pauses.length) return path
  const timed: Pose[] = []
  let covered = 0
  let next = 0
  for (const p of path) {
    const prev = timed.at(-1)
    if (prev) covered += Math.hypot(p.x - prev.x, p.y - prev.y)
    timed.push(p)
    while (next < pauses.length && covered + 0.001 >= pauses[next] / distance * total) {
      timed.push(p)
      next++
    }
  }
  return timed
}

export function poseAt(path: Pose[], progress: number): Pose {
  const i = Math.floor(progress)
  const a = path[i]
  const b = path[i + 1] ?? a
  const t = progress - i
  return {
    x: a.x + (b.x - a.x) * t,
    y: a.y + (b.y - a.y) * t,
    heading: ((a.heading + (b.heading - a.heading) * t) % 360 + 360) % 360,
  }
}
