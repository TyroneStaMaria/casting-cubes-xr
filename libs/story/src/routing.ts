import { traceDetour, type Pose } from "./motion.ts"
import type { Point } from "./simulation.ts"

// Two turning circles, plus a preferred gap between them for passing.
export const clearance = 33
const margin = 15
export const passing = clearance + margin

function squared(a: Point, b: Point) {
  return (a.x - b.x) ** 2 + (a.y - b.y) ** 2
}

// Both paths spend one speed unit per sample. Between samples their relative
// position traces a line, even after the shorter path has come to rest.
export function closestPass(a: Pose[], b: Pose[]) {
  let nearest = squared(a[0], b[0])
  for (let i = 1; i < Math.max(a.length, b.length); i++) {
    const from = a[i - 1] ?? a.at(-1)!
    const other = b[i - 1] ?? b.at(-1)!
    const x = from.x - other.x
    const y = from.y - other.y
    const dx = (a[i] ?? from).x - (b[i] ?? other).x - x
    const dy = (a[i] ?? from).y - (b[i] ?? other).y - y
    const length2 = dx * dx + dy * dy
    if (!length2) continue
    const t = Math.max(0, Math.min(1, -(x * dx + y * dy) / length2))
    nearest = Math.min(nearest, (x + t * dx) ** 2 + (y + t * dy) ** 2)
    if (nearest < clearance ** 2) break
  }
  return Math.sqrt(nearest)
}

// Check the whole chord. A rover already inside the extra margin may move
// out of it, and a safe destination inside that margin remains reachable.
function visible(a: Point, b: Point, obstacles: Point[], radius: number) {
  const dx = b.x - a.x
  const dy = b.y - a.y
  const length2 = dx * dx + dy * dy
  if (!length2) return true
  return obstacles.every(o => {
    const t = ((o.x - a.x) * dx + (o.y - a.y) * dy) / length2
    if (t <= 0 || t >= 1) return true
    const nearest = (a.x + t * dx - o.x) ** 2 + (a.y + t * dy - o.y) ** 2
    return nearest >= Math.min(radius ** 2, squared(a, o), squared(b, o))
  })
}

// Find a short way around the stationary rovers. At most five obstacles
// contribute waypoints. Circumscribe each circle so even the chords are safe.
function bypass(section: Pose[], obstacles: Point[], inside: (p: Point) => boolean, radius: number) {
  const start = section[0]
  const end = section.at(-1)!
  const direct = visible(start, end, obstacles, radius)
  if (direct && squared(start, end) >= margin ** 2) return [start, end]
  const nodes: Point[] = [start, end]
  const sides = 16
  const r = radius / Math.cos(Math.PI / sides) + 0.01
  for (const o of obstacles) {
    for (let i = 0; i < sides; i++) {
      const angle = i * 2 * Math.PI / sides
      const p = { x: o.x + r * Math.cos(angle), y: o.y + r * Math.sin(angle) }
      if (inside(p) && obstacles.every(other => squared(p, other) >= radius ** 2)) nodes.push(p)
    }
  }

  // A stroke that doubles back would otherwise shrink to a point. Route its
  // tip along the obstacle, keeping as much of the excursion as possible.
  if (direct) {
    const tip = section.reduce((a, b) => squared(start, a) > squared(start, b) ? a : b)
    const reach = Math.sqrt(squared(start, tip))
    const error = (p: Point) => squared(tip, p) + (Math.sqrt(squared(start, p)) - reach) ** 2
    const via = nodes.slice(2).filter(p => {
      const excursion = squared(start, p)
      return excursion > 0 && excursion <= (reach + margin) ** 2
        && visible(start, p, obstacles, radius) && visible(p, end, obstacles, radius)
    })
      .sort((a, b) => error(a) - error(b))[0]
    if (via) return [start, via, end]
    return
  }

  // Dijkstra's algorithm, with edges checked only when they can improve a route.
  const costs = nodes.map(() => Infinity)
  const previous: number[] = []
  const visited = new Set<number>()
  costs[0] = 0
  while (true) {
    let i = -1
    for (let j = 0; j < nodes.length; j++) {
      if (!visited.has(j) && costs[j] < (costs[i] ?? Infinity)) i = j
    }
    if (i === -1) return
    if (i === 1) {
      const route: Point[] = [end]
      while (i !== 0) {
        i = previous[i]
        route.unshift(nodes[i])
      }
      return route
    }
    visited.add(i)
    for (let j = 0; j < nodes.length; j++) {
      if (visited.has(j)) continue
      const cost = costs[i] + Math.sqrt(squared(nodes[i], nodes[j]))
      if (cost < costs[j] && visible(nodes[i], nodes[j], obstacles, radius)) {
        costs[j] = cost
        previous[j] = i
      }
    }
  }
}

// Replace only the stretches that pass too close. Never move a destination,
// cut across a clear part of the drawing or relax the hard collision limit.
export function routeAround(path: Pose[], obstacles: Point[], inside: (p: Point) => boolean, reverse: boolean) {
  const last = path.length - 1
  if (!last || !path.every(inside) || obstacles.some(o =>
    squared(path[0], o) < clearance ** 2 || squared(path[last], o) < clearance ** 2)) return

  const near = (p: Point) => obstacles.some(o => squared(p, o) < passing ** 2)
  const result: Pose[] = []
  let cursor = 0
  let offset = 0
  function keepThrough(index: number) {
    while (cursor <= index) {
      const p = path[cursor++]
      result.push(offset ? { ...p, heading: p.heading + offset } : p)
    }
  }

  // Start steering a little before the obstacle, without crossing a pause,
  // pivot or previously adapted section.
  function approach(index: number, step: number) {
    let i = index
    while (i + step >= cursor && i + step <= last) {
      const next = path[i + step]
      if (near(next) || !squared(path[i], next) || squared(path[index], next) > margin ** 2) break
      i += step
    }
    return i
  }

  for (let i = 0; i < last;) {
    let a = i++
    if (!near(path[i]) && !(a === 0 && near(path[a]))) continue
    while (i < last && near(path[i])) i++
    let blocked = false
    for (let k = a + 1; k <= i; k++) {
      if (obstacles.some(o => squared(path[k], o) < clearance ** 2)
        || !visible(path[k - 1], path[k], obstacles, clearance)) {
        blocked = true
        break
      }
    }
    // Keep safe turns, loops and approaches to a nearby endpoint intact.
    if (!blocked && visible(path[a], path[i], obstacles, passing)) continue
    a = approach(a, -1)
    i = approach(i, 1)
    const section = path.slice(a, i + 1)
    // Use the original safe route if there isn't room for the extra margin.
    let route = bypass(section, obstacles, inside, passing)
    if (!route && !blocked) continue
    route ??= bypass(section, obstacles, inside, clearance + Math.floor(margin / 2))
      ?? bypass(section, obstacles, inside, clearance + 0.1)
    if (!route) return
    const detour = traceDetour(section, route, reverse)
    keepThrough(a)
    for (const p of detour.slice(1)) result.push({ ...p, heading: p.heading + offset })
    offset += detour.at(-1)!.heading - path[i].heading
    cursor = i + 1
  }
  if (!result.length) return path
  keepThrough(last)
  return result
}
