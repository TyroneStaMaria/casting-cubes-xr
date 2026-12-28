import type { Primitive, Sample } from "@casting-cubes/contracts"

function reach(point: Sample) {
  return Math.hypot(point.x, point.y)
}

function pathNames(samples: readonly Sample[]) {
  if (samples.length < 2) return []
  const end = samples.at(-1)!
  const farthest = samples.reduce((a, b) => reach(a) > reach(b) ? a : b)
  const returns = reach(end) < reach(farthest) * 0.4

  // Measure bends across the line of travel, ignoring small wobbles of the hand.
  // For a path that comes back, use the farthest point as the end of that line.
  const axis = returns ? farthest : end
  const length = reach(axis)
  const offsets = samples.map(p => (axis.x * p.y - axis.y * p.x) / length)
  const tolerance = Math.max(3, length * 0.1)
  const left = Math.min(...offsets) < -tolerance
  const right = Math.max(...offsets) > tolerance
  if (returns) return left || right
    ? ["Loop", "Victory lap", "Circle back"]
    : ["Out and back", "Fetch", "Scout ahead"]
  if (left && right) return ["Zigzag", "Weave", "Dodge"]
  if (samples.some((p, i) => i > 0 && p.ms - samples[i - 1].ms >= 300 &&
    Math.hypot(p.x - samples[i - 1].x, p.y - samples[i - 1].y) < 2)) {
    return ["Stop and go", "Hesitate", "Sneak"]
  }
  if (left || right) return ["Curve", "Swoop", "Go around"]
  if (Math.abs(end.y) > Math.abs(end.x)) return [end.y < 0 ? "Veer left" : "Veer right", "Sidestep", "Dodge"]
  if (end.x < 0) return ["Head back", "Retreat", "Slip away"]
  return ["Straight ahead", "Approach", length < 40 ? "Tiptoe" : "Rush ahead"]
}

function ideasFor(movement: Primitive) {
  if (movement.kind === "path") return pathNames(movement.samples)
  if (movement.kind === "turn") {
    const side = movement.degrees < 0 ? "left" : "right"
    const angle = Math.abs(movement.degrees)
    if (angle >= 300) return [`Spin ${side}`, "Twirl", "Celebrate"]
    if (angle >= 150) return [`Turn ${side}`, "Look back", "Turn around"]
    return [`Turn ${side}`, `Peek ${side}`, "Look around"]
  }
  if (movement.dots < 0) return ["Backward", "Back away", "Retreat"]
  return ["Forward", "Approach", movement.dots < 40 ? "Tiptoe" : "Charge"]
}

export function movementNames(movement: Primitive, library: Primitive[], original?: Primitive, generated: readonly string[] = []) {
  const taken = new Set(library.filter(m => m !== original).map(m => m.name.toLowerCase()))
  const local = ideasFor(movement).map(base => {
    let name = base
    for (let i = 2; taken.has(name.toLowerCase()); i++) name = `${base} ${i}`
    return name
  })
  // Keep the default stable while AI ideas load. Fill any duplicates with local choices.
  const suggestions: string[] = []
  for (const idea of [...generated, ...local]) {
    const name = idea.trim().replace(/\s+/g, " ")
    if (taken.has(name.toLowerCase())) continue
    taken.add(name.toLowerCase())
    suggestions.push(name)
    if (suggestions.length === 3) break
  }
  return { defaultName: local[0], suggestions }
}
