import type { SimulatorState } from "@casting-cubes/contracts"

// Simple Position ID mat, in the same dots as the Unity Playground scene.
export const mat = { x: 98, y: 142, width: 304, height: 216, margin: 22 }
export const limits = {
  x: { min: mat.x + mat.margin, max: mat.x + mat.width - mat.margin },
  y: { min: mat.y + mat.margin, max: mat.y + mat.height - mat.margin },
}

export type Point = { x: number; y: number }
export type Rover = SimulatorState["rovers"][number] & { target: Point }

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

export function onMat({ x, y }: Point) {
  return Number.isInteger(x) && Number.isInteger(y)
    && x >= limits.x.min && x <= limits.x.max && y >= limits.y.min && y <= limits.y.max
}

// Approximate each cube by its turning circle, including the corners.
export function occupied(rovers: Rover[], id: number, point: Point) {
  return rovers.some(other => other.id !== id && distance(point, other) < 33)
}

export function advance(rovers: Rover[], seconds: number, speed: number) {
  const next = [...rovers]
  for (const [index, rover] of rovers.entries()) {
    if (rover.status !== "Moving") continue

    const { x, y, target } = rover
    const remaining = distance(rover, target)
    const fraction = remaining === 0 ? 1 : Math.min(1, speed * seconds / remaining)
    const point = {
      x: x + (target.x - x) * fraction,
      y: y + (target.y - y) * fraction,
    }
    if (occupied(next, rover.id, point)) {
      next[index] = { ...rover, status: "Blocked" }
      continue
    }
    // Mat headings increase clockwise, with zero pointing to the right.
    const angle = Math.atan2(target.y - y, target.x - x) * 180 / Math.PI
    next[index] = {
      ...rover,
      ...point,
      heading: (angle + 360) % 360,
      status: fraction === 1 ? "Arrived" : "Moving",
    }
  }
  return next
}
