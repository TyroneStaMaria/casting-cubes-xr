import { useId, useRef, type PointerEvent } from "react"
import { distance, limits, mat, onMat, type Point, type Rover } from "./simulation"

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

function Destination({ rover }: { rover: Rover }) {
  const { target, x, y } = rover
  if (!onMat(target) || distance(rover, target) < 1) return null
  return (
    <g className={`rover-${rover.id}`}>
      <line x1={x} y1={y} x2={target.x} y2={target.y} stroke="currentColor"
        strokeWidth=".9" strokeDasharray="2.4 3" strokeLinecap="round" />
      <g transform={`translate(${target.x} ${target.y})`}>
        <circle r="10" fill="currentColor" opacity=".11" />
        <circle r="6.2" stroke="currentColor" fill="#172b3b" strokeWidth=".85" />
        <circle r="2.4" fill="currentColor" />
        <text className="target-label" y={target.y < 185 ? 16 : -11}>{target.x}, {target.y}</text>
      </g>
    </g>
  )
}

type Props = {
  rovers: Rover[]
  selected: Rover
  showGrid: boolean
  select: (id: number) => void
  place: (id: number, point: Point) => void
  aim: (point: Point) => void
}

function toMat(event: PointerEvent<SVGSVGElement>) {
  const screen = new DOMPoint(event.clientX, event.clientY)
  return screen.matrixTransform(event.currentTarget.getScreenCTM()!.inverse())
}

function bounded(x: number, y: number): Point {
  return {
    x: Math.round(Math.max(limits.x.min, Math.min(x, limits.x.max))),
    y: Math.round(Math.max(limits.y.min, Math.min(y, limits.y.max))),
  }
}

export function Playmat({ rovers, selected, showGrid, select, place, aim }: Props) {
  const drag = useRef<{ id: number; offset: Point } | null>(null)

  function begin(event: PointerEvent<SVGSVGElement>) {
    if (event.button !== 0 || !event.isPrimary) return
    const { x, y } = toMat(event)
    const hit = (event.target as Element).closest("[data-rover]")
    const rover = rovers.find(r => r.id === Number(hit?.getAttribute("data-rover")))
    event.currentTarget.setPointerCapture(event.pointerId)
    if (rover) {
      select(rover.id)
      drag.current = { id: rover.id, offset: { x: x - rover.x, y: y - rover.y } }
    } else {
      aim(bounded(x, y))
    }
  }

  function move(event: PointerEvent<SVGSVGElement>) {
    if (!event.currentTarget.hasPointerCapture(event.pointerId)) return
    const { x, y } = toMat(event)
    if (drag.current) {
      const { id, offset } = drag.current
      place(id, bounded(x - offset.x, y - offset.y))
    } else {
      aim(bounded(x, y))
    }
  }

  return (
    <svg className="mat" viewBox={`${mat.x} ${mat.y} ${mat.width} ${mat.height}`}
      aria-label="Playmat. Drag a rover to place it or click the mat to choose a destination."
      onPointerDown={begin} onPointerMove={move} onLostPointerCapture={() => { drag.current = null }}>
      {showGrid && <Grid />}
      <rect x={limits.x.min} y={limits.y.min} width={mat.width - 2 * mat.margin}
        height={mat.height - 2 * mat.margin} rx="2" className="boundary" />
      <path className="corners" d="M120 172v-6q0-2 2-2h6 M372 164h6q2 0 2 2v6 M380 328v6q0 2-2 2h-6 M128 336h-6q-2 0-2-2v-6" />
      {rovers.map(r => (r.id === selected.id || r.status === "Moving") &&
        <Destination key={r.id} rover={r} />)}
      {rovers.map(r => (
        <g key={r.id} className={`rover rover-${r.id}`} data-rover={r.id}
          transform={`translate(${r.x} ${r.y})`}>
          <circle r="17" fill="transparent" />
          {r.id === selected.id && (
            <circle r="16" stroke="currentColor" strokeWidth=".85" fill="currentColor" fillOpacity=".11" />
          )}
          <g transform={`rotate(${r.heading + 90})`}>
            <path d="M0 -21.5L3.3 -17.7H-3.3Z" fill="currentColor" />
            <g className="shell"><RoverBody /></g>
          </g>
          <text className="rover-label" y={r.y > 325 ? -24 : 25}>Rover {r.id}</text>
        </g>
      ))}
    </svg>
  )
}
