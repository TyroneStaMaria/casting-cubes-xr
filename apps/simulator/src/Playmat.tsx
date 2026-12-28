import { memo, useId, useRef, type PointerEvent } from "react"
import { farmGate } from "@casting-cubes/contracts"
import { X } from "lucide-react"
import { placeAt, zoneSize, type Zone } from "./landmarks"
import { addSample, localOffset, signedTurn, type Pose } from "./motion"
import { bounded, distance, inside, limits, mat, onMat, positionZone, type Point, type Rover } from "./simulation"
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

function LandmarkIcon({ index }: { index?: number }) {
  if (index === 0) return (
    <g strokeLinejoin="round">
      <path d="M-11 10V-1l4-6 7-4 7 4 4 6v11Z" fill="#cf6451" />
      <path d="M-13 0l5-8 8-4 8 4 5 8M-12 10h24" fill="none" stroke="#ffe3c2" strokeWidth="1.8" />
      <path d="M-5 10V0H5v10L-5 0M5 0l-10 10" fill="#903e37" stroke="#ffebcf" strokeWidth="1.2" />
      <rect x="-2.4" y="-7" width="4.8" height="3.5" rx=".6" fill="#ffda93" />
    </g>
  )
  if (index === 1) return (
    <g strokeLinecap="round" strokeLinejoin="round">
      <path d="M-16 9h32M-13 8l-3-4M13 8l3-5M-7 8l1-3" stroke="#89c995" strokeWidth="1.5" />
      <path d="M-10-5h20L-10 5h20" stroke="#dca776" strokeWidth="2.5" fill="none" />
      {[-11, 11].map(x => <path key={x} d="M-2 9V-8l2-2 2 2V9Z" transform={`translate(${x} 0)`} fill="#ffe1a8" />)}
    </g>
  )
  if (index === 2) return (
    <g stroke="#aa7129" strokeLinejoin="round">
      {[[0, -5], [-7, 4], [7, 4]].map(([x, y]) => (
        <g key={x} transform={`translate(${x} ${y})`}>
          <rect x="-7" y="-5" width="14" height="10" rx="2" fill="#f5bd50" />
          <path d="M-4-4v8M4-4v8" stroke="#c78630" strokeWidth="1.5" />
          <path d="M-2-2h4M-2 1h3" stroke="#ffdf80" />
        </g>
      ))}
    </g>
  )
  if (index === 3) return (
    <g strokeLinecap="round">
      <path d="M-15 2Q-15-5-5-5T8-3Q17-2 15 5T-5 9Q-16 9-15 2" fill="#3999bc" />
      <path d="M-8 3q3 2 6 0t6 0M3 6h5" stroke="#a8ecfc" fill="none" strokeWidth="1.2" />
      <path d="M-10 0v-9M-7-2v-9M-10 0l-4-5" stroke="#92d693" strokeWidth="1.5" />
      <path d="M-10-6v-3M-7-8v-3" stroke="#efb461" strokeWidth="2" />
      <ellipse cx="8" rx="4" ry="2" fill="#99d480" />
    </g>
  )
  return <path d="M0 11C-3 7-9 1-9-3a9 9 0 1 1 18 0C9 1 3 7 0 11ZM-3-3a3 3 0 1 0 6 0 3 3 0 1 0-6 0" fillRule="evenodd" fill="currentColor" />
}

const placeColors = ["#ffac98", "#a3daa0", "#ffcf71", "#80d9ff"]
const placeIds = [0, 1, 2, 3] as const

function Landmarks({ story, occupied }: { story: ReturnType<typeof useStory>; occupied: (number | undefined)[] }) {
  const { landmarks, busy, draft, goal, run, zones, placement } = story
  const preview = placement?.preview
  const visible = preview ? [...zones.filter(z => z.id !== preview.id), preview] : zones
  const { width, height, radius } = zoneSize
  const enabled = !busy && !draft && !placement
  return (
    <g opacity={draft || story.recording || story.preview ? 0.3 : 1}>
      {visible.map(({ id, x, y }) => (
        <g key={id} className="landmark" data-zone={id} transform={`translate(${x} ${y})`}
          data-preview={preview?.id === id} data-conflict={preview?.id === id && story.conflict}
          color={placeColors[id]}
          role="button" aria-label={`Guide next turn to ${landmarks[id]}`} aria-pressed={goal === id}
          aria-disabled={!enabled || story.finished} tabIndex={enabled && !story.finished ? 0 : -1}
          data-active={run?.beat?.actions.some(a => a.departure === id || a.visit?.zone === id)}
          onKeyDown={event => {
            if (event.key === "Enter" || event.key === " ") {
              event.preventDefault()
              story.choosePlace(id)
            }
          }}>
          <rect x={-width / 2} y={-height / 2} width={width} height={height} rx={radius} />
          <g transform="translate(0 -5)" opacity={occupied.includes(id) ? 0.35 : 1}>
            <LandmarkIcon index={story.isFarm ? id : undefined} />
          </g>
          {!occupied.includes(id) && <text y="16">{landmarks[id]}</text>}
        </g>
      ))}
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
  const color = path.every(inside) ? "currentColor" : "#ffa293"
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

function toMat(event: PointerEvent, svg: SVGSVGElement) {
  const screen = new DOMPoint(event.clientX, event.clientY)
  return screen.matrixTransform(svg.getScreenCTM()!.inverse())
}

type PlaceDrag = {
  pointer: number
  source: "tray" | "landmark" | "mat"
  start: Point
  offset: Point
  selected: boolean
  moved: boolean
}

export function Playmat({ rovers, selected, showGrid, teaching, select, place, aim }: Props) {
  const board = useRef<SVGSVGElement>(null)
  const placing = useRef<PlaceDrag | null>(null)
  const placement = teaching?.placement
  const drag = useRef<{ rover: Rover; start: Point; time: number; angle: number; turn: number } | null>(null)
  const recording = teaching?.recording
  const draft = teaching?.draft?.movement
  const movement = recording ?? draft
  const demonstration = teaching?.demonstration ?? teaching?.preview?.path
  const labelGap = movement?.kind === "turn" ? 35 : 25

  function beginPlace(event: PointerEvent, id: Zone["id"], source: PlaceDrag["source"]) {
    if (!teaching || teaching.busy || draft || event.button !== 0 || !event.isPrimary) return
    const start = toMat(event, board.current!)
    const zone = source === "landmark" && teaching.zones.find(z => z.id === id)
    placing.current = {
      pointer: event.pointerId, source, start, selected: placement?.id === id, moved: false,
      offset: zone ? { x: zone.x - start.x, y: zone.y - start.y } : { x: 0, y: 0 },
    }
    event.currentTarget.setPointerCapture(event.pointerId)
    teaching.setPlacement({ id, preview: source === "mat" ? positionZone(id, start, teaching.isFarm) : undefined })
  }

  function movePlace(event: PointerEvent, done = false) {
    const current = placing.current
    if (!current || current.pointer !== event.pointerId) return
    if (done) placing.current = null
    if (!teaching || !placement) return
    const { id } = placement
    const point = toMat(event, board.current!)
    if (distance(point, current.start) >= 3) current.moved = true
    if (current.source !== "mat" && !current.moved) {
      if (done && current.source === "landmark") teaching.choosePlace(id)
      else if (done) teaching.setPlacement(current.selected ? undefined : { id })
      return
    }
    const { x, y } = point
    if (x < mat.x || x > mat.x + mat.width || y < mat.y || y > mat.y + mat.height) {
      teaching.setPlacement(done ? undefined : { id })
      return
    }
    const zone = positionZone(id, { x: x + current.offset.x, y: y + current.offset.y }, teaching.isFarm)
    if (done) teaching.updateZone(id, zone)
    else teaching.setPlacement({ id, preview: zone })
  }

  function endPlacementDrag() {
    if (!placing.current) return
    placing.current = null
    teaching?.setPlacement(undefined)
  }

  function begin(event: PointerEvent<SVGSVGElement>) {
    if (event.button !== 0 || !event.isPrimary || teaching?.busy) return
    const target = event.target as Element
    if (placement) return beginPlace(event, placement.id, "mat")
    const zone = target.closest("[data-zone]")
    if (zone) return beginPlace(event, Number(zone.getAttribute("data-zone")) as Zone["id"], "landmark")
    const { x, y } = toMat(event, event.currentTarget)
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
    if (teaching && placement && !placing.current && !done && event.pointerType === "mouse") {
      const { id } = placement
      teaching.setPlacement({ id, preview: positionZone(id, toMat(event, event.currentTarget), teaching.isFarm) })
      return
    }
    if (!event.currentTarget.hasPointerCapture(event.pointerId)) return
    if (placing.current) return movePlace(event, done)
    const { x, y } = toMat(event, event.currentTarget)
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

  const pose = teaching?.preview?.pose ?? (recording && demonstration?.at(-1))
  // Draw the teaching rover on top, even when the gesture crosses another rover.
  const displayed = demonstration
    ? [...rovers.filter(r => r.id !== selected.id), { ...selected, ...pose }]
    : rovers
  const occupied = displayed.map(r => teaching && !demonstration && !placement ? placeAt(r, teaching.zones) : undefined)
  // Make room for the labels of dancers immediately below, especially when
  // the lower dancer's label has flipped above it near the mat edge.
  const above = displayed.map((r, i) => r.y + labelGap > (occupied[i] === undefined ? 350 : 341)
    || (!demonstration && r.y > 185 && displayed.some(other =>
      other.y > r.y && other.y - r.y < 60 && Math.abs(other.x - r.x) < 28)))
  const performers = teaching?.run ? teaching.run.beat?.actions.map(a => a.rover)
    : demonstration ? undefined : teaching?.performers
  const playmat = (
    <svg ref={board} className="mat" data-teaching={!!teaching} data-placing={!!placement}
      viewBox={`${mat.x} ${mat.y} ${mat.width} ${mat.height}`}
      aria-label={teaching ? "Playmat. Place a landmark, tap it to guide the story, or drag a rover to teach a movement."
        : "Playmat. Drag a rover to place it or click the mat to choose a destination."}
      onPointerDown={begin} onPointerMove={move} onPointerUp={event => move(event, true)}
      onPointerLeave={() => {
        if (placement?.preview && !placing.current) teaching?.setPlacement({ id: placement.id })
      }}
      onLostPointerCapture={() => { endPlacementDrag(); drag.current = null; teaching?.setRecording(null) }}>
      {showGrid && <Grid />}
      {teaching && <Landmarks story={teaching} occupied={occupied} />}
      <rect x={limits.x.min} y={limits.y.min} width={mat.width - 2 * mat.margin}
        height={mat.height - 2 * mat.margin} rx="2" className="boundary" />
      <path className="corners" d="M120 172v-6q0-2 2-2h6 M372 164h6q2 0 2 2v6 M380 328v6q0 2-2 2h-6 M128 336h-6q-2 0-2-2v-6" />
      {demonstration && <g color="#6fe7dc"><Guide path={demonstration} turning={movement?.kind === "turn"} /></g>}
      {rovers.map(r => r.motion && <g key={r.id} className={`rover-${r.id}`}>
        <Guide path={r.motion.path} turning={false} />
      </g>)}
      {rovers.map(r => ((!teaching && r.id === selected.id) || r.status === "Moving") &&
        <Destination key={r.id} rover={r} />)}
      {displayed.map((r, i) => (
        <g key={r.id} className={`rover rover-${r.id}`} data-rover={r.id}
          opacity={demonstration && r.id !== selected.id ? 0.3 : 1}
          transform={`translate(${r.x} ${r.y})`}>
          <circle r="17" fill="transparent" />
          {(performers?.length ? performers.includes(r.id) : r.id === selected.id) && (
            <circle r="16" stroke="currentColor" strokeWidth={performers?.length ? 1.5 : 0.85} fill="currentColor" fillOpacity=".11" />
          )}
          <g transform={`rotate(${r.heading + 90})`}>
            <path d="M0 -21.5L3.3 -17.7H-3.3Z" fill="currentColor" />
            <g className="shell"><RoverBody /></g>
          </g>
          <text className="rover-label" y={above[i] ? -labelGap : labelGap}>
            {teaching?.roleFor(r.id) ?? `Rover ${r.id}`}
            {occupied[i] !== undefined && (
              <tspan x="0" dy={above[i] ? -8 : 8} fill={placeColors[occupied[i]]}>
                {teaching?.landmarks[occupied[i]]}
              </tspan>
            )}
          </text>
        </g>
      ))}
    </svg>
  )
  if (!teaching) return playmat
  const { landmarks, zones, setPlacement, updateZone } = teaching
  const disabled = teaching.busy || !!draft
  return <>
    {playmat}
    <div className="landmark-tray" role="group" aria-label="Landmarks">
      {placeIds.map(id => {
        const zone = zones.find(z => z.id === id)
        const name = landmarks[id]
        const purpose = teaching.purposes?.[id]
        const active = placement?.id === id
        const action = `${zone ? "Reposition" : "Place"} ${name}`
        const hint = teaching.isFarm && id === farmGate
          ? "Drag along the top edge or use Left and Right, then Enter."
          : "Drag onto the mat or select and tap. Arrow keys to position, Enter to place."
        return (
          <div className="landmark-tool" key={id}>
            <button className="place" disabled={disabled} aria-label={action} aria-description={purpose} aria-pressed={active}
              title={`${action}${purpose ? ` · ${purpose}` : ""} · ${hint}`}
              onPointerDown={event => beginPlace(event, id, "tray")}
              onPointerMove={event => movePlace(event)} onPointerUp={event => movePlace(event, true)}
              onLostPointerCapture={endPlacementDrag}
              onClick={event => {
                // Pointer releases already handled both taps and drags.
                if (event.detail !== 0) return
                if (active && placement.preview) updateZone(id, placement.preview)
                else setPlacement(active ? undefined : { id })
              }}
              onKeyDown={event => {
                const { key } = event
                if (!key.startsWith("Arrow")) return
                event.preventDefault()
                const { x, y } = (active && placement.preview) || zone || { x: 250, y: 250 }
                setPlacement({ id, preview: positionZone(id, {
                  x: x + (key === "ArrowLeft" ? -5 : key === "ArrowRight" ? 5 : 0),
                  y: y + (key === "ArrowUp" ? -5 : key === "ArrowDown" ? 5 : 0),
                }, teaching.isFarm) })
              }}>
              <svg viewBox="-20 -20 40 40" aria-hidden="true" color={placeColors[id]}>
                <LandmarkIcon index={teaching.isFarm ? id : undefined} />
              </svg>
              <span>{name}{purpose && <small>{purpose}</small>}</span>
            </button>
            {zone && <button className="unplace" aria-label={`Remove ${name} from mat`} title="Remove from mat"
              disabled={disabled} onClick={() => updateZone(id)}><X /></button>}
          </div>
        )
      })}
    </div>
  </>
}
