import { pigCast, pigLandmarks, pigZones } from "@casting-cubes/contracts"
import { pigPlaceAt, zoneSize } from "@casting-cubes/story/landmarks"
import { clearance } from "@casting-cubes/story/routing"
import { mat } from "@casting-cubes/story/simulation"
import { ArrowRight, BookOpen, Grab, Lasso, LoaderCircle, Play, RotateCcw, Users } from "lucide-react"
import { dragLeg, lasso } from "./gesture"
import { MatBase, MatCube, toMat } from "./Playmat"
import type { useDirector } from "./useDirector"

type Director = ReturnType<typeof useDirector>
const colors = ["#ffcf71", "#efb68d", "#ff998c", "#9bdcb3"]

function Village({ director }: { director: Director }) {
  const scene = director.turn?.cue ?? director.last
  const { width, height, radius } = zoneSize
  return (scene?.zones ?? pigZones).map(({ id, x, y }) => (
    <g key={id} className="landmark" data-zone={id} color={colors[id]} transform={`translate(${x} ${y})`}
      data-active={director.turn?.cue.goal === id}>
      <rect x={-width / 2} y={-height / 2} width={width} height={height} rx={radius} />
      <text y={id === 3 ? 42 : -36}>{(scene?.landmarks ?? pigLandmarks)[id]}</text>
      <g fill="none" stroke="currentColor" strokeWidth="1.4" strokeLinecap="round" strokeLinejoin="round">
        {id === 3 ? <path d="M-18 5Q-8-16 1-4Q10-11 18 5M-3-2Q9 2 0 4T5 11M-11-3v-7m-3 3 3-6 3 6Z" /> : <>
          <path d="M-10-1V10H10V-1M-13 1 0-11 13 1M-3 10V3H3V10" />
          {id === 0 && <path d="m-10 0 4-5m0 5 4-8m0 8 2-11L2 0m4 0-4-8m8 8-4-5" />}
          {id === 1 && <path d="M-7 0v10M7 0v10M-4-3h8M-2-6h4" />}
          {id === 2 && <path d="M-9 0H9M-9 4h5m8 0h5M-9 7h5m8 0h5M-6 0v4m12-4v4M0-4V0" />}
        </>}
      </g>
    </g>
  ))
}

export function DirectedMat({ director, showGrid }: { director: Director; showGrid: boolean }) {
  const { turn, actor, rovers, moving } = director
  const gesture = turn?.gesture
  const spot = turn?.cue.spot
  const loop = gesture?.kind === "lasso" ? gesture.points : undefined
  const enclosed = loop && lasso(rovers, loop)
  const valid = enclosed?.length === 1 && enclosed[0] === actor
  const leg = actor && gesture?.kind === "fist"
    ? dragLeg(rovers, actor, gesture.points[0], gesture.points.at(-1)!) : undefined
  const target = moving ? actor?.target : leg?.target
  const selected = turn?.step === "fist" || moving

  return (
    <svg className="mat directed" data-step={turn?.step} viewBox={`${mat.x} ${mat.y} ${mat.width} ${mat.height}`}
      aria-label="Playmat. Lasso only the highlighted cube, then right-drag or drag on touch to move it."
      onContextMenu={event => event.preventDefault()}
      onPointerDown={event => {
        if (!event.isPrimary || !turn || moving || (event.button !== 0 && event.button !== 2)) return
        event.currentTarget.setPointerCapture(event.pointerId)
        director.begin(event.pointerId, toMat(event, event.currentTarget), event.button === 2, event.pointerType !== "mouse")
      }}
      onPointerMove={event => {
        if (gesture) director.drag(event.pointerId, toMat(event, event.currentTarget))
      }}
      onPointerUp={event => director.drag(event.pointerId, toMat(event, event.currentTarget), true)}
      onPointerCancel={event => director.cancelGesture(event.pointerId)}
      onLostPointerCapture={event => director.cancelGesture(event.pointerId)}>
      <MatBase showGrid={showGrid}><Village director={director} /></MatBase>
      {rovers.map(r => {
        const lit = r === actor
        const above = r.y > 310 || (r.y > 195 && rovers.some(other =>
          other.y > r.y && other.y - r.y < 48 && Math.abs(other.x - r.x) < 30))
        return (
          <g className={`rover rover-${r.id}`} key={r.id} data-rover={r.id} data-lit={lit} transform={`translate(${r.x} ${r.y})`}>
            {!lit && turn?.step === "fist" && <circle r={clearance} className="clearance" />}
            {(lit || enclosed?.includes(r)) && <circle r="16" stroke={lit ? "currentColor" : "#ffa293"}
              strokeWidth="1.5" strokeDasharray={selected || enclosed?.includes(r) ? undefined : "3 2"}
              fill="currentColor" fillOpacity=".12" />}
            <MatCube heading={r.heading} />
            <text className="cube-id" y="2.5">{r.id}</text>
            <text className="rover-label" y={above ? -24 : 25}>{pigCast[r.id - 1]}</text>
          </g>
        )
      })}
      {spot && !moving && <g transform={`translate(${spot.x} ${spot.y})`} role="img" aria-label="Suggested landing spot">
        <circle r="4.3" fill="#142637" stroke="white" strokeWidth="1.1" />
        <circle r="2" fill="#6fe7dc" />
      </g>}
      {loop && <polygon points={loop.map(p => `${p.x},${p.y}`).join(" ")} strokeWidth="1.2"
        color={valid ? "#6fe7dc" : "#fff"} stroke="currentColor" fill="currentColor" fillOpacity=".08" />}
      {actor && target && <g stroke={leg?.issue ? "#ffa293" : "#6fe7dc"} strokeWidth="1.3" fill="none">
        <line x1={actor.x} y1={actor.y} x2={target.x} y2={target.y} strokeDasharray="2.4 2" />
        <rect x={target.x - 11} y={target.y - 11} width="22" height="22" rx="3" />
        <circle cx={target.x} cy={target.y} r="2" />
      </g>}
    </svg>
  )
}

export function DirectorCaption({ director }: { director: Director }) {
  const { turn, last, finished } = director
  const cue = turn?.cue
  return <div className="director-caption" role="status">
    {turn && cue && <div className="hints">
      <span>{turn.step === "lasso" ? <Lasso /> : <Grab />}
        {turn.hint ?? (turn.step === "lasso" ? `Lasso #${cue.rover} ${cue.cast[cue.rover - 1]}.`
          : turn.step === "moving" ? "Moving… Press Esc to stop."
          : `Selected · Aim for any clear spot near ${cue.landmarks[cue.goal]}. The dot is a suggestion.`)}
      </span>
    </div>}
    {last && <div className="caption">
      <div className="actors"><strong className={`actor rover-${last.rover}`}>{finished ? "The end" : `Turn ${last.number}`}</strong></div>
      <span>{last.narration}</span>
    </div>}
  </div>
}

export function DirectorPanel({ director }: { director: Director }) {
  const { rovers, turn, last, finished, loading, error } = director
  const cue = turn?.cue
  const scene = cue ?? last
  const landmarks = scene?.landmarks ?? pigLandmarks
  return <div className="panel story director">
    <div>
      <h3><BookOpen />The Three Little Pigs</h3>
      <div role="status">
        {cue ? <>
          <small className="turn-number">Turn {cue.number} of {cue.total}</small>
          <strong>{cue.direction}</strong>
        </> : finished ? <p className="ending"><strong>The end</strong> · All {last?.total} turns complete</p>
          : loading ? <p className="thinking"><LoaderCircle />Preparing the {last ? "next" : "first"} direction…</p>
          : error ? <p className="story-error">{error}</p>
          : last ? <p>Story paused after turn {last.number}.</p>
          : <p>Move the named cube near the highlighted place to reveal the next passage. The outline and dot are guides.</p>}
      </div>
      {!cue && !loading && <button className="move" onClick={finished ? director.reset : () => void director.prepare()}>
        {finished ? <><RotateCcw />Start over</> : <><Play />{error ? "Retry" : last ? "Continue story" : "Start story"}</>}
      </button>}
    </div>
    <div className="cast">
      <h3><Users />Cast</h3>
      {rovers.map(r => {
        const active = cue?.rover === r.id
        const place = pigPlaceAt(r, scene?.zones ?? pigZones)
        return <div key={r.id} className={`row-heading rover-${r.id}`} aria-current={active ? "step" : undefined}>
          <b>{r.id}</b><strong>{pigCast[r.id - 1]}</strong>
          {active ? <span><ArrowRight />{landmarks[cue.goal]}</span> : <span>{place === undefined ? "On the mat" : landmarks[place]}</span>}
        </div>
      })}
    </div>
    <div className="controls">
      <p aria-current={turn?.step === "lasso" ? "step" : undefined}><Lasso /><span><b>Lasso</b> · Left-drag a loop around the highlighted cube.</span></p>
      <p aria-current={turn?.step === "fist" ? "step" : undefined}><Grab /><span><b>Fist</b> · Right-drag to preview. Release to move. Use short moves to go around other cubes.</span></p>
      <p>On touchscreens, draw the loop, then drag with one finger.</p>
    </div>
  </div>
}
