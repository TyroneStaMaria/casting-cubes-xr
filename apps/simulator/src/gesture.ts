import type { Sample } from "@casting-cubes/contracts"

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
