import { pigZones, type Visit } from "@casting-cubes/contracts"
import { signedTurn, type Pose } from "./motion.ts"

// The drawn outlines and the planner use the same rounded rectangles in mat dots.
export const zoneSize = { width: 70, height: 54, radius: 5 }
type ZoneId = Visit["zone"]
export type Zone = { id: ZoneId; x: number; y: number }

export function overlaps(zone: Zone, zones: readonly Zone[]) {
  return zones.some(other => other.id !== zone.id &&
    Math.abs(other.x - zone.x) <= zoneSize.width && Math.abs(other.y - zone.y) <= zoneSize.height)
}

export function distanceToPlace(p: Pose, zone: Zone) {
  const { width, height, radius } = zoneSize
  const dx = Math.max(0, Math.abs(p.x - zone.x) - width / 2 + radius)
  const dy = Math.max(0, Math.abs(p.y - zone.y) - height / 2 + radius)
  return Math.max(0, Math.hypot(dx, dy) - radius)
}

export function placeAt(p: Pose, zones: readonly Zone[]) {
  return zones.find(z => distanceToPlace(p, z) === 0)?.id
}

// Match Unity's StoryZone.GuideMargin. A 10-dot margin keeps the LLM-led
// guides distinct across the 22-dot gap between adjacent house outlines.
export function pigPlaceAt(p: Pose, zones: readonly Zone[] = pigZones) {
  return zones.find(z => distanceToPlace(p, z) <= 10)?.id
}

// Count crossings along the routed path, including the middle of a drawing.
export function crossedZones(previous: readonly number[], path: Pose[], zones: readonly Zone[]) {
  return zones.filter(z => previous.includes(z.id) || path.some(p => distanceToPlace(p, z) === 0)).map(z => z.id)
}

export function facesPlace(p: Pose, zone: Zone) {
  const bearing = Math.atan2(zone.y - p.y, zone.x - p.x) * 180 / Math.PI
  return Math.abs(signedTurn(bearing - p.heading)) <= 25
}

function relation(start: Pose, end: Pose, zone: Zone, crossed: readonly number[]): Visit["relation"] | undefined {
  const before = distanceToPlace(start, zone)
  const after = distanceToPlace(end, zone)
  if (after === 0) return before === 0 ? "stay" : "arrive"
  // Departures are measured separately, even when another place is reached.
  if (before === 0) return
  if (crossed.includes(zone.id)) return "pass"
  // A sideways move that shaves a dot off the distance isn't an approach.
  const travel = Math.hypot(end.x - start.x, end.y - start.y)
  if (before - after >= Math.max(1, travel / 3)) return "approach"
  if (facesPlace(end, zone) && !facesPlace(start, zone) && after <= before) return "face"
}

export function visitFor(start: Pose, end: Pose, crossed: readonly number[], zones: readonly Zone[], preferred?: ZoneId) {
  const priority = { arrive: 6, pass: 5, stay: 4, approach: 3, leave: 2, face: 1 }
  let best: Visit | undefined
  let nearest = Infinity
  for (const zone of zones) {
    const action = relation(start, end, zone, crossed)
    if (!action) continue
    // When moving toward several places, favor the intended one, then the nearest.
    if (best && priority[action] < priority[best.relation]) continue
    const distance = distanceToPlace(end, zone)
    if (best?.relation === action && zone.id !== preferred) {
      if (best.zone === preferred || nearest <= distance) continue
    }
    best = { zone: zone.id, relation: action }
    nearest = distance
  }
  return best
}
