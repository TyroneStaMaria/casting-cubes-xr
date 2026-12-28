import { memo, useId, useRef, type PointerEvent } from "react"
import { farmAnimals } from "@casting-cubes/contracts"
import { addSample, localOffset, signedTurn, type Pose } from "./motion"
import { bounded, distance, inside, limits, mat, onMat, type Point, type Rover } from "./simulation"
import type { useStory } from "./useStory"

export function RoverBody() {
  const paint = useId()
  return (
    <g>
      <defs>
        <linearGradient id={paint} x2="0" y2="1">
          <stop stopColor="#fff" />
          <stop offset="0.69" stopColor="#edf3f7" />
          <stop offset="1" stopColor="#c1cfde" />
        </linearGradient>
      </defs>
      <rect x="-11.5" y="-10.5" width="23" height="23" rx="6" fill="#8295a7" />
      <rect x="-11.5" y="-11.5" width="23" height="22.5" rx="6" fill={`url(#${paint})`} />
      <rect x="-12.4" y="-4.5" width="24.8" height="9" rx="2" fill="currentColor" />
      <rect x="-10.5" y="-5.5" width="21" height="11" rx="3" fill={`url(#${paint})`} />
      <rect x="-9" y="-8.5" width="18" height="13" rx="5" fill="#101e2c" />
      <path d="M-7.8 -3Q-8 -7.5 -3 -7.5H3Q7 -7.5 7.8 -5Q0 -6 -7.8 -3" fill="#314454" />
      {[-4, 4].map(x => (
        <rect key={x} x={x - 1.45} y="-4.5" width="2.9" height="5.3" rx="1.45" fill="currentColor" />
      ))}
      <rect x="-3.3" y="6.4" width="6.6" height="1.7" rx=".85" fill="currentColor" />
    </g>
  )
}

function Grid() {
  return (
    <g className="grid">
      <defs>
        <pattern id="dots" patternUnits="userSpaceOnUse" width="10" height="10" x="5" y="5">
          <circle cx="5" cy="5" r=".48" fill="#7e9cbb" opacity=".49" />
        </pattern>
      </defs>
      <rect x="120" y="164" width="260" height="172" fill="url(#dots)" />
      {[150, 200, 250, 300, 350].map(x => (
        <g key={x}>
          <path d={`M${x} 164v172`} />
          <text x={x} y="156">{x}</text>
        </g>
      ))}
      {[200, 250, 300].map(y => (
        <g key={y}>
          <path d={`M120 ${y}h260`} />
          <text x="109" y={y + 2}>{y}</text>
        </g>
      ))}
      <path className="origin" d="M246 250h8m-4 -4v8" />
    </g>
  )
}

const Guide = memo(function Guide({ path, turning }: { path: Pose[]; turning: boolean }) {
  const start = path[0]
  const end = path[path.length - 1]
  const color = path.every(inside) ? "#6fe7dc" : "#ffa293"
  if (turning) {
    const ring = path.map(p => {
      const a = p.heading * Math.PI / 180
      return `${24 * Math.cos(a)},${24 * Math.sin(a)}`
    })
    return (
      <g data-turn="" transform={`translate(${start.x} ${start.y})`} className="turn-guide">
        <circle r="24" fill="none" stroke="transparent" strokeWidth="12" />
        <circle r="24" fill="none" stroke="#adcadf" strokeDasharray="1 2" strokeWidth=".7" />
        <polyline points={ring.join(" ")} stroke={color} strokeWidth="1.4" fill="none" />
        <g data-handle="" transform={`rotate(${end.heading})`}>
          <circle cx="24" r="4.2" fill={color} stroke="#172b3b" strokeWidth=".8" />
          <path d="M23 -1.8L26 0 23 1.8Z" fill="#172b3b" />
        </g>
      </g>
    )
  }
  return (
    <g pointerEvents="none" stroke={color} fill="none">
      <polyline points={path.map(p => `${p.x},${p.y}`).join(" ")} strokeWidth="1.3"
        strokeDasharray="3 2" strokeLinecap="round" strokeLinejoin="round" />
      <circle cx={start.x} cy={start.y} r="2.5" />
      <circle cx={end.x} cy={end.y} r="3" fill={color} />
    </g>
  )
})

function Destination({ rover }: { rover: Rover }) {
  const { target, x, y } = rover
  if (rover.motion || !onMat(target) || distance(rover, target) < 1) return null
  const atTop = target.y < 185
  return (
    <g className={`rover-${rover.id}`}>
      <line x1={x} y1={y} x2={target.x} y2={target.y} stroke="currentColor"
        strokeWidth=".9" strokeDasharray="2.4 3" strokeLinecap="round" />
      <g transform={`translate(${target.x} ${target.y})`}>
        <circle r="10" fill="currentColor" opacity=".11" />
        <circle r="6.2" stroke="currentColor" fill="#172b3b" strokeWidth=".85" />
        <circle r="2.4" fill="currentColor" />
        <text className="target-label" x={atTop ? (target.x > 350 ? -27 : 27) : 0} y={atTop ? 2 : -11}>
          {target.x}, {target.y}
        </text>
      </g>
    </g>
  )
}

type Props = {
  rovers: Rover[]
  selected: Rover
  showGrid: boolean
  teaching?: ReturnType<typeof useStory>
  select: (id: number) => void
  place: (id: number, point: Point) => void
  aim: (point: Point) => void
}

function toMat(event: PointerEvent<SVGSVGElement>) {
  const screen = new DOMPoint(event.clientX, event.clientY)
  return screen.matrixTransform(event.currentTarget.getScreenCTM()!.inverse())
}

export function Playmat({ rovers, selected, showGrid, teaching, select, place, aim }: Props) {
  const drag = useRef<{ rover: Rover; start: Point; time: number; angle: number; turn: number } | null>(null)
  const recording = teaching?.recording
  const draft = teaching?.draft?.movement
  const movement = recording ?? draft
  const demonstration = teaching?.demonstration ?? teaching?.preview?.path
  const guide = demonstration ?? rovers.find(r => r.motion)?.motion?.path
  const labelGap = movement?.kind === "turn" ? 35 : 25

  function begin(event: PointerEvent<SVGSVGElement>) {
    if (event.button !== 0 || !event.isPrimary || teaching?.busy) return
    const { x, y } = toMat(event)
    const target = event.target as Element
    const ring = target.closest("[data-turn]")
    const rover = ring ? selected : rovers.find(r => r.id === Number(target.closest("[data-rover]")?.getAttribute("data-rover")))
    if (!rover) {
      if (teaching) return
      event.currentTarget.setPointerCapture(event.pointerId)
      aim(bounded(x, y))
      return
    }
    select(rover.id)
    if (draft?.kind === "turn" && !ring) return
    event.currentTarget.setPointerCapture(event.pointerId)
    const angle = Math.atan2(y - rover.y, x - rover.x) * 180 / Math.PI
    const turn = draft?.kind === "turn" && target.closest("[data-handle]")
      ? draft.degrees : signedTurn(angle - rover.heading)
    drag.current = {
      rover, start: { x, y }, time: event.timeStamp, angle, turn,
    }
    if (teaching) {
      if (draft?.kind === "move") teaching.setRecording({ ...draft, dots: 0 })
      else if (draft?.kind === "turn") teaching.setRecording({ ...draft, degrees: turn })
      else teaching.setRecording({
        kind: "path", name: draft?.name ?? "", samples: [{ x: 0, y: 0, ms: 0 }],
      })
    }
  }

  function move(event: PointerEvent<SVGSVGElement>, done = false) {
    if (!event.currentTarget.hasPointerCapture(event.pointerId)) return
    const { x, y } = toMat(event)
    const current = drag.current
    if (!current) {
      if (!teaching && !done) aim(bounded(x, y))
      return
    }
    const { rover, start, time } = current
    const dx = x - start.x
    const dy = y - start.y
    if (!teaching) {
      if (!done) place(rover.id, bounded(rover.x + dx, rover.y + dy))
      return
    }
    if (!recording) return
    let next = recording
    if (recording.kind === "turn") {
      const angle = Math.atan2(y - rover.y, x - rover.x) * 180 / Math.PI
      current.turn = Math.max(-360, Math.min(360, current.turn + signedTurn(angle - current.angle)))
      current.angle = angle
      next = { ...recording, degrees: Math.round(current.turn / 5) * 5 }
    } else if (recording.kind === "move") {
      const dots = localOffset(rover.heading, dx, dy).x
      if (done && Math.abs(dots) < 2) return
      next = { ...recording, dots: Math.max(-150, Math.min(150, dots)) }
    } else {
      const point = bounded(rover.x + dx, rover.y + dy)
      const offset = localOffset(rover.heading, point.x - rover.x, point.y - rover.y)
      const samples = addSample(recording.samples, { ...offset, ms: Math.round(event.timeStamp - time) })
      next = { ...recording, samples }
    }
    if (done) teaching.capture(next)
    else teaching.setRecording(next)
  }

  const pose = teaching?.preview?.pose ?? (recording && guide?.at(-1))
  // Draw the teaching rover on top, even when the gesture crosses another rover.
  const displayed = demonstration
    ? [...rovers.filter(r => r.id !== selected.id), { ...selected, ...pose }]
    : rovers
  return (
    <svg className="mat" data-teaching={!!teaching} viewBox={`${mat.x} ${mat.y} ${mat.width} ${mat.height}`}
      aria-label={teaching ? "Playmat. Select a rover or drag it to teach a reusable movement."
        : "Playmat. Drag a rover to place it or click the mat to choose a destination."}
      onPointerDown={begin} onPointerMove={move} onPointerUp={event => move(event, true)}
      onLostPointerCapture={() => { drag.current = null; teaching?.setRecording(null) }}>
      {showGrid && <Grid />}
      <rect x={limits.x.min} y={limits.y.min} width={mat.width - 2 * mat.margin}
        height={mat.height - 2 * mat.margin} rx="2" className="boundary" />
      <path className="corners" d="M120 172v-6q0-2 2-2h6 M372 164h6q2 0 2 2v6 M380 328v6q0 2-2 2h-6 M128 336h-6q-2 0-2-2v-6" />
      {guide && <Guide path={guide} turning={movement?.kind === "turn"} />}
      {rovers.map(r => ((!teaching && r.id === selected.id) || r.status === "Moving") &&
        <Destination key={r.id} rover={r} />)}
      {displayed.map(r => (
        <g key={r.id} className={`rover rover-${r.id}`} data-rover={r.id}
          opacity={demonstration && r.id !== selected.id ? 0.3 : 1}
          transform={`translate(${r.x} ${r.y})`}>
          <circle r="17" fill="transparent" />
          {r.id === selected.id && (
            <circle r="16" stroke="currentColor" strokeWidth=".85" fill="currentColor" fillOpacity=".11" />
          )}
          <g transform={`rotate(${r.heading + 90})`}>
            <path d="M0 -21.5L3.3 -17.7H-3.3Z" fill="currentColor" />
            <g className="shell"><RoverBody /></g>
          </g>
          <text className="rover-label" y={r.y + labelGap > 350 ? -labelGap : labelGap}>
            Rover {r.id}{teaching?.isFarm && ` · ${farmAnimals[r.id - 1].name}`}
          </text>
        </g>
      ))}
    </svg>
  )
}
