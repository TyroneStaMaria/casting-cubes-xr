import { useEffect, useRef, useState } from "react"
import { createRoot } from "react-dom/client"
import {
  Check, Copy, CornerDownLeft, Grid2x2, MousePointer2, Move, Navigation,
  RotateCcw, Square, Target,
} from "lucide-react"
import { Playmat, RoverBody } from "./Playmat"
import { ServerStatus } from "./ServerStatus"
import {
  advance, distance, initialRovers, limits, mat, occupied, onMat, snapshot, type Point, type Rover,
} from "./simulation"
import "./style.css"

const defaultSpeed = 80

function stopAll(rovers: Rover[]): Rover[] {
  return rovers.map(r => r.status === "Moving" ? { ...r, status: "Stopped" } : r)
}

function RoverRow({ rover, selected, select }: {
  rover: Rover; selected: boolean; select: () => void
}) {
  return (
    <button type="button" className={`row rover-${rover.id}`} aria-pressed={selected} onClick={select}>
      <svg viewBox="-14 -14 28 28" width="40" height="40" aria-hidden="true"><RoverBody /></svg>
      <span className="row-content">
        <span className="row-heading">
          <strong>Rover {rover.id}</strong>
          <span className="status" data-status={rover.status}>{rover.status}</span>
        </span>
        <span className="pose">
          <span>X <b>{Math.round(rover.x)}</b></span>
          <span>Y <b>{Math.round(rover.y)}</b></span>
          <span title="Heading"><Navigation size={13} style={{ transform: `rotate(${rover.heading + 45}deg)` }} />
            <b>{Math.round(rover.heading) % 360}°</b>
          </span>
        </span>
      </span>
    </button>
  )
}

function App() {
  const [rovers, setRovers] = useState(initialRovers)
  const [selection, select] = useState(1)
  const [speed, setSpeed] = useState(defaultSpeed)
  const [showGrid, setShowGrid] = useState(true)
  const [copyLabel, setCopyLabel] = useState("Copy state")
  const moveButton = useRef<HTMLButtonElement>(null)
  const selected = rovers.find(r => r.id === selection)!
  const moving = rovers.some(r => r.status === "Moving")
  const active = selected.status === "Moving"
  const target = selected.target
  const valid = onMat(target)
  const taken = occupied(rovers, selection, target)
  const atTarget = distance(selected, target) < 0.01

  useEffect(() => {
    if (!moving) return
    let last = performance.now()
    let frame = requestAnimationFrame(tick)
    function tick(now: number) {
      const elapsed = Math.max(0, Math.min((now - last) / 1000, 0.05))
      last = now
      setRovers(current => advance(current, elapsed, speed))
      frame = requestAnimationFrame(tick)
    }
    return () => cancelAnimationFrame(frame)
  }, [moving, speed])

  useEffect(() => {
    function onKey(event: KeyboardEvent) {
      if (event.code === "Space" && moving) {
        event.preventDefault()
        setRovers(stopAll)
      } else if (event.key === "Enter" && event.target === document.body && !event.repeat) {
        moveButton.current?.click()
      }
    }
    window.addEventListener("keydown", onKey)
    return () => window.removeEventListener("keydown", onKey)
  }, [moving])

  function update(id: number, patch: Partial<Rover>) {
    setRovers(current => current.map(r => r.id === id ? { ...r, ...patch } : r))
  }

  function place(id: number, point: Point) {
    if (!occupied(rovers, id, point)) update(id, { ...point, status: "Idle" })
  }

  function aim(point: Point) {
    update(selection, { target: point, status: "Idle" })
  }

  function reset() {
    setRovers(initialRovers())
    select(1)
    setSpeed(defaultSpeed)
  }

  async function copyState() {
    try {
      await navigator.clipboard.writeText(JSON.stringify(snapshot(rovers), null, 2))
      setCopyLabel("Copied")
    } catch {
      setCopyLabel("Copy failed")
    }
    setTimeout(() => setCopyLabel("Copy state"), 1800)
  }

  return (
    <>
      <header>
        <div className="wrap bar">
          <div className="brand">
            <img src="/cube.svg" width="33" height="35" alt="" />
            Casting Cubes <span>Simulator</span>
          </div>
          <div className="actions">
            <ServerStatus rovers={rovers} />
            <button className="reset" onClick={reset}><RotateCcw />Reset</button>
            <button className="stop" onClick={() => setRovers(stopAll)} aria-keyshortcuts="Space">
              <Square fill="currentColor" />Stop all <kbd>Space</kbd>
            </button>
          </div>
        </div>
      </header>
      <main className="wrap">
        <section>
          <div className="toolbar">
            <h1>Playmat <span>{mat.width} × {mat.height} dots</span></h1>
            <button className="tool" onClick={() => setShowGrid(!showGrid)} aria-pressed={showGrid}>
              <Grid2x2 />Grid <span className="switch" />
            </button>
          </div>
          <Playmat rovers={rovers} selected={selected} showGrid={showGrid} select={select}
            place={place} aim={aim} />
          <div className="hints">
            <span><Move />Drag a rover to reposition</span>
            <span><MousePointer2 />Click the mat to set a destination</span>
          </div>
        </section>
        <section className="inspector">
          <div className="toolbar">
            <h2>Rovers</h2>
            <button className="tool" onClick={copyState} aria-live="polite">
              {copyLabel === "Copied" ? <Check /> : <Copy />}{copyLabel}
            </button>
          </div>
          <div className="panel">
            <div className="rows">
              {rovers.map(r => <RoverRow key={r.id} rover={r} selected={selection === r.id}
                select={() => select(r.id)} />)}
            </div>
            <form onSubmit={event => {
              event.preventDefault()
              if (valid && !taken && !atTarget && !active) update(selection, { status: "Moving" })
            }}>
              <h3><Target />Destination</h3>
              <div className="coordinates">
                {(["x", "y"] as const).map(axis => (
                  <label key={axis}>
                    {axis.toUpperCase()}
                    <input type="number" required {...limits[axis]}
                      value={Number.isNaN(target[axis]) ? "" : target[axis]}
                      onChange={e => aim({ ...target, [axis]: e.currentTarget.valueAsNumber })} />
                  </label>
                ))}
              </div>
              <div className={atTarget ? "message arrived" : "message"} role="status">
                {!valid ? `Use whole dots from X ${limits.x.min}–${limits.x.max} and Y ${limits.y.min}–${limits.y.max}.`
                  : taken ? "Another rover occupies this destination."
                  : selected.status === "Blocked" ? "Path blocked. Choose a different destination."
                  : atTarget ? "At destination. Choose another point."
                  : null}
              </div>
              <label className="speed">
                <span>Speed <output>{speed} <span>dots/s</span></output></span>
                <input type="range" min={20} max={200} step={10} value={speed}
                  style={{ backgroundSize: `${(speed - 20) / 1.8}% 100%` }}
                  onChange={e => setSpeed(e.currentTarget.valueAsNumber)} />
              </label>
              <button ref={moveButton} className="move" aria-keyshortcuts="Enter"
                disabled={!valid || taken || atTarget || active}>
                <Navigation fill="currentColor" />
                {active ? "Moving" : "Move"} Rover {selection}
                <CornerDownLeft className="enter" />
              </button>
            </form>
          </div>
        </section>
      </main>
    </>
  )
}

createRoot(document.getElementById("root")!).render(<App />)
