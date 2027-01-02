import { useEffect, useEffectEvent, useRef, useState } from "react"
import { createRoot } from "react-dom/client"
import { maxRobots, minRobots } from "@casting-cubes/contracts"
import {
  BookOpen, Bot, Check, Copy, CornerDownLeft, Grid2x2, Hand, MousePointer2, Move, Navigation,
  Plus, RotateCcw, Sparkles, Square, Target,
} from "lucide-react"
import { DirectedMat, DirectorCaption, DirectorPanel } from "./DirectedStory"
import { Playmat, RoverBody } from "./Playmat"
import { ServerStatus } from "./ServerStatus"
import { ActionLabel, StoryPanel } from "./StoryPanel"
import { defaultSpeed } from "@casting-cubes/story/motion"
import { useDirector } from "./useDirector"
import { useStory } from "./useStory"
import {
  advance, limits, mat, occupied, onMat, resizeRovers, snapshot, stopAll, type Point, type Rover,
} from "@casting-cubes/story/simulation"
import "./style.css"
import "./story.css"
import "./director.css"

type Mode = "story" | "directed" | "rovers"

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
  const [rovers, setRovers] = useState(() => resizeRovers([], minRobots))
  const [selection, select] = useState(1)
  const [speed, setSpeed] = useState(defaultSpeed)
  const [showGrid, setShowGrid] = useState(true)
  const [mode, setMode] = useState<Mode>("story")
  const showStory = mode === "story"
  const directed = mode === "directed"
  const selected = rovers.find(r => r.id === selection)!
  const story = useStory(rovers, setRovers, selected, speed, showStory)
  const director = useDirector()
  const [copyLabel, setCopyLabel] = useState("Copy state")
  const moveButton = useRef<HTMLButtonElement>(null)
  const moving = directed ? director.moving : story.moving
  const updateRovers = directed ? director.setRovers : setRovers
  const motionSpeed = directed ? defaultSpeed : speed
  const beat = !story.draft && !story.recording && !story.preview && !story.placement && story.beat
  const active = selected.status === "Moving"
  const target = selected.target
  const valid = onMat(target)
  const taken = occupied(rovers, selection, target)
  const atTarget = Math.round(selected.x) === target.x && Math.round(selected.y) === target.y

  useEffect(() => {
    if (!moving) return
    let last = performance.now()
    let frame = requestAnimationFrame(tick)
    function tick(now: number) {
      const elapsed = Math.max(0, Math.min((now - last) / 1000, 0.05))
      last = now
      updateRovers(current => advance(current, elapsed, motionSpeed))
      frame = requestAnimationFrame(tick)
    }
    return () => cancelAnimationFrame(frame)
  }, [moving, motionSpeed, updateRovers])

  function stopRovers(pauseStory = false) {
    story.cancel(pauseStory)
    setRovers(stopAll)
  }

  const stop = directed ? director.stop : () => stopRovers(showStory)

  function changeMode(next: Mode) {
    if (mode === next) return
    if (directed) director.stop()
    // A prepared Human-led turn remains valid on its separate mat until
    // Rovers can change the poses it was planned against.
    const active = story.busy || story.loading || story.draft || story.placement
    if (next === "rovers" || (next === "directed" && active)) stopRovers()
    setMode(next)
  }

  const onKey = useEffectEvent((event: KeyboardEvent) => {
    const editing = event.target instanceof HTMLInputElement || event.target instanceof HTMLTextAreaElement
    const space = event.code === "Space" && !editing
    if (directed) {
      if (event.key === "Escape" || (space && (moving || director.loading || director.turn?.gesture))) {
        event.preventDefault()
        stop()
      }
      return
    }
    const active = story.busy || story.loading
    if ((space && active) || (event.key === "Escape" && (active || story.ready || story.naming))) {
      event.preventDefault()
      stop()
    } else if (event.key === "Escape" && story.placement) {
      story.setPlacement(undefined)
    } else if (event.key === "Escape" && story.draft) {
      story.changeDraft(null)
    } else if (event.key === "Enter" && event.target === document.body && !event.repeat) {
      moveButton.current?.click()
    }
  })

  useEffect(() => {
    window.addEventListener("keydown", onKey)
    return () => window.removeEventListener("keydown", onKey)
  }, [])

  function update(id: number, patch: Partial<Rover>) {
    setRovers(current => {
      const manual = current.some(r => r.motion) ? stopAll(current) : current
      return manual.map(r => r.id === id ? { ...r, ...patch } : r)
    })
  }

  function place(id: number, point: Point) {
    if (occupied(rovers, id, point)) {
      if (rovers.some(r => r.motion)) stop()
      return
    }
    update(id, { ...point, status: "Idle" })
  }

  function aim(point: Point) {
    story.cancel()
    update(selection, { target: point, status: "Idle" })
  }

  function changeCount(count: number) {
    if (story.busy) return
    setRovers(resizeRovers(rovers, count))
    if (selection > count) select(1)
    story.setPerformers(story.performers.filter(id => id <= count))
  }

  function reset() {
    if (directed) return director.reset()
    story.resetStage()
    setRovers(resizeRovers([], rovers.length))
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
            <ServerStatus rovers={directed ? director.rovers : rovers} />
            <button className="reset" onClick={reset}><RotateCcw />Reset</button>
            <button className="stop" onClick={stop} aria-keyshortcuts="Space Escape">
              <Square fill="currentColor" />Stop all <kbd>Esc</kbd>
            </button>
          </div>
        </div>
      </header>
      <main className="wrap">
        <section>
          <div className="toolbar">
            <h1>Playmat <span>{mat.width} × {mat.height} dots</span></h1>
            {directed ? <span className="robot-count">{director.rovers.length} cubes</span> : <label className="robot-count">
              Robots
              <select value={rovers.length} disabled={story.busy}
                onChange={event => changeCount(Number(event.target.value))}>
                {Array.from({ length: maxRobots - minRobots + 1 }, (_, i) =>
                  <option key={i} value={i + minRobots}>{i + minRobots}</option>)}
              </select>
            </label>}
            <button className="tool" onClick={() => setShowGrid(!showGrid)} aria-pressed={showGrid}>
              <Grid2x2 />Grid <span className="switch" />
            </button>
          </div>
          {directed ? <DirectedMat director={director} showGrid={showGrid} />
            : <Playmat key={mode} rovers={rovers} selected={selected} showGrid={showGrid} select={select}
              teaching={showStory ? story : undefined} place={place} aim={aim} />}
        </section>
        {directed ? <DirectorCaption director={director} />
          : showStory && beat && (story.goal === undefined || story.playing || story.loading) ? (
          <div className="caption" role="status">
            <ActionLabel beat={beat} story={story} />
            <span>{beat.narration}</span>
          </div>
        ) : <div className="hints">
          {showStory ? <span role="status"><Hand />
            {story.preview ? `Previewing on ${story.roleFor(selection) ?? `Rover ${selection}`} · Esc to stop`
              : story.loading ? "Loading the next cue…"
              : story.recording ? "Release to finish the demonstration or press Esc to cancel."
              : story.draft?.movement.kind === "turn" ? "Drag the round handle around the cube to teach a turn."
              : story.draft?.movement.kind === "move" ? "Drag the rover along its heading to set the distance."
              : story.draft ? "Drag the cube to draw a path. Hold still to pause."
              : story.conflict ? "Landmarks need their own space. Choose another spot or press Esc to cancel."
              : story.placement ? `Tap the mat to place ${story.landmarks[story.placement.id]}. Press Esc to cancel.`
              : story.goal !== undefined ? `Next turn · ${story.landmarks[story.goal]}. Tap the same place to clear it.`
              : story.unnamed ? "Drag a marker onto the mat. Your first story turn will name the places."
              : story.zones.length ? "Drag a landmark to move it. Tap it to guide the next turn."
              : "Drag a landmark onto the mat or select one and tap to place it."}
          </span> : <>
            <span><Move />Drag a rover to reposition</span>
            <span><MousePointer2 />Click the mat to set a destination</span>
          </>}
        </div>}
        <section className="inspector">
          <div className="toolbar">
            <div className="tabs">
              <button aria-pressed={showStory} onClick={() => changeMode("story")}><BookOpen />Human-led</button>
              <button aria-pressed={directed} onClick={() => changeMode("directed")}><Sparkles />LLM-led</button>
              <button aria-pressed={mode === "rovers"} onClick={() => changeMode("rovers")}><Bot />Rovers</button>
            </div>
            {showStory ? (
              <button className="tool" disabled={!story.text && !story.draft && !story.recording && !story.zones.length}
                onClick={() => { reset(); story.edit("") }}>
                <Plus />New story
              </button>
            ) : !directed && <button className="tool" onClick={copyState} aria-live="polite">
              {copyLabel === "Copied" ? <Check /> : <Copy />}{copyLabel}
            </button>}
          </div>
          {directed ? <DirectorPanel director={director} />
            : showStory ? <StoryPanel story={story} stop={stop} reset={reset} /> : <div className="panel">
            <div className={rovers.length > 2 ? "rows compact" : "rows"}>
              {rovers.map(r => <RoverRow key={r.id} rover={r} selected={selection === r.id}
                select={() => select(r.id)} />)}
            </div>
            <form onSubmit={event => {
              event.preventDefault()
              if (valid && !taken && !atTarget && !active) {
                update(selection, { status: "Moving" })
              }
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
              <div className={atTarget && selected.status === "Arrived" ? "message arrived" : "message"} role="status">
                {!valid ? `Use whole dots from X ${limits.x.min}–${limits.x.max} and Y ${limits.y.min}–${limits.y.max}.`
                  : selected.motion ? null
                  : selected.status === "Blocked" ? "Path blocked. Choose a different destination."
                  : taken ? "Another rover occupies this destination."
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
          </div>}
        </section>
      </main>
    </>
  )
}

createRoot(document.getElementById("root")!).render(<App />)
