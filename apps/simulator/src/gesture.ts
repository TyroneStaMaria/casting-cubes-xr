import type { Sample } from "@casting-cubes/contracts"
import { clearance, closestPass } from "@casting-cubes/story/routing"
import { distance, onMat, type Point, type Rover } from "@casting-cubes/story/simulation"

// Match the XR lasso. Ignore taps and straight strokes, then count crossings
// of a ray from each cube center, including the closing edge of the loop.
export function lasso(rovers: Rover[], points: Point[]) {
  const start = points[0]
  let twiceArea = 0
  for (let i = 2; i < points.length; i++) {
    const a = points[i - 1], b = points[i]
    twiceArea += Math.abs((a.x - start.x) * (b.y - start.y) - (a.y - start.y) * (b.x - start.x))
  }
  if (twiceArea < 256) return []
  return rovers.filter(({ x, y }) => {
    let inside = false
    let a = points.at(-1)!
    for (const b of points) {
      if ((a.y > y) !== (b.y > y) && x < a.x + (y - a.y) * (b.x - a.x) / (b.y - a.y)) inside = !inside
      a = b
    }
    return inside
  })
}

// A fist translates the selected cube by the drag offset, wherever it starts.
// Check the entire straight leg before release. The user chooses each detour.
export function dragLeg(rovers: Rover[], actor: Rover, start: Point, end: Point) {
  const target = { x: Math.round(actor.x + end.x - start.x), y: Math.round(actor.y + end.y - start.y) }
  const path = [actor, { ...target, heading: actor.heading }]
  const issue = distance(start, end) < 6 ? "Drag a little farther to move."
    : !onMat(target) ? "Keep the target inside the dotted mat boundary."
    : rovers.some(r => r.id !== actor.id && closestPass(path, [r]) < clearance)
    ? "Path blocked. Make a shorter move around the other cube."
    : undefined
  return { target, issue }
}

// Drawings start at the local origin. Project small wobbles onto the chord
// without changing the timing or flattening a bend or a return journey.
export function straighten(samples: readonly Sample[]) {
  const { x, y } = samples.at(-1)!
  const length = Math.hypot(x, y)
  if (length < 12) return samples
  const tolerance = Math.min(4, Math.max(2, length * 0.05))
  let furthest = 0
  const line: Sample[] = []
  for (const point of samples) {
    const along = (point.x * x + point.y * y) / length
    const across = (point.x * y - point.y * x) / length
    if (Math.abs(across) > tolerance || along < furthest - tolerance) return samples
    furthest = Math.max(furthest, along)
    const t = Math.min(1, furthest / length)
    line.push({ x: Math.round(x * t), y: Math.round(y * t), ms: point.ms })
  }
  return line
}
