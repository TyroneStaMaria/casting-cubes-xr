// Mat headings and signed turns increase clockwise. Distances and radii are in dots.
export type Pose = { x: number; y: number; heading: number }
export type MetaAction =
  | { kind: "linear"; dots: number; pace: number }
  | { kind: "spin"; degrees: number }
  | { kind: "curve"; radius: number; degrees: number }

export function linear(dots: number, pace = 1): MetaAction {
  return { kind: "linear", dots, pace }
}

export function spin(degrees: number): MetaAction {
  return { kind: "spin", degrees }
}

export function curve(radius: number, degrees: number): MetaAction {
  return { kind: "curve", radius, degrees }
}

const rad = Math.PI / 180

// One sample per dot of the speed budget. For a spin, measure travel at the cube's edge.
// Keep angles unwrapped along the path so a whole revolution survives interpolation.
export function trace({ x, y, heading }: Pose, steps: MetaAction[]) {
  const path = [{ x, y, heading }]
  for (const step of steps) {
    const from = path[path.length - 1]
    const start = from.heading * rad
    const degrees = step.kind === "linear" ? 0 : step.degrees
    const length = step.kind === "linear" ? Math.abs(step.dots) / step.pace
      : Math.abs(degrees) * rad * (step.kind === "spin" ? 16 : step.radius)
    const count = Math.ceil(length)
    for (let i = 1; i <= count; i++) {
      const t = i / count
      const angle = from.heading + degrees * t
      let { x, y } = from
      if (step.kind === "linear") {
        x += step.dots * t * Math.cos(start)
        y += step.dots * t * Math.sin(start)
      } else if (step.kind === "curve") {
        const radius = Math.sign(degrees) * step.radius
        x += radius * (Math.sin(angle * rad) - Math.sin(start))
        y += radius * (Math.cos(start) - Math.cos(angle * rad))
      }
      path.push({ x, y, heading: angle })
    }
  }
  return path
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
