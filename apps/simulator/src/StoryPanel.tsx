import { Fragment, useEffect, useRef, useState } from "react"
import {
  ArrowUp, BookOpen, Feather, Library, LoaderCircle, MapPin, Music2, Pencil, Play, Plus,
  RotateCw, Route, Sparkles, Square, Trash2, X,
} from "lucide-react"
import type { Primitive, StoryBeat } from "@casting-cubes/contracts"
import { beatsPerPlay, blankMovement, describe, farmRhyme, type useStory } from "./useStory"

type Story = ReturnType<typeof useStory>

const types = [
  { kind: "move", title: "Move", icon: ArrowUp },
  { kind: "turn", title: "Rotate", icon: RotateCw },
  { kind: "path", title: "Draw", icon: Route },
] as const

function defaultName(movement: Primitive, library: Primitive[]) {
  const base = movement.kind === "path" ? "Path" : movement.kind === "turn"
    ? movement.degrees < 0 ? "Turn left" : "Turn right"
    : movement.dots < 0 ? "Backward" : "Forward"
  let name = base
  for (let i = 2; library.some(m => m.name.toLowerCase() === name.toLowerCase()); i++) name = `${base} ${i}`
  return name
}

function MovementEditor({ story }: { story: Story }) {
  const { draft, busy, recording, library } = story
  const { original, movement } = draft!
  const shown = recording ?? movement
  const suggested = defaultName(movement, library)
  const name = movement.name.trim() || suggested
  const turning = shown.kind === "turn"
  const amount = turning ? shown.degrees : shown.kind === "move" ? shown.dots : 0
  const max = turning ? 360 : 150
  const valid = shown.kind === "path" ? shown.samples.length > 1 : amount !== 0

  function change(next: Primitive) {
    story.changeDraft({ original, movement: { ...next, name: movement.name } })
  }

  function setAmount(value: number) {
    const n = Math.max(-max, Math.min(max, Math.round(value || 0)))
    if (movement.kind === "move") change({ ...movement, dots: n })
    if (movement.kind === "turn") change({ ...movement, degrees: n })
  }

  return (
    <>
      <div className="editor">
        <div className="row-heading">
          <h3><Pencil />{original ? "Edit movement" : "Teach a movement"}</h3>
          <button className="icon" aria-label="Cancel teaching" disabled={busy} onClick={() => story.changeDraft(null)}><X /></button>
        </div>
        <p>Teaching and previews ignore other rovers. During the story, rovers steer around each other.</p>
        <div className="types" role="group" aria-label="Movement type">
          {types.map(({ kind, title, icon: Icon }) => (
            <button key={kind} aria-pressed={kind === movement.kind} disabled={busy}
              onClick={() => { if (kind !== movement.kind) change(blankMovement(kind)) }}><Icon />{title}</button>
          ))}
        </div>
        {shown.kind === "path" ? (
          <div className="drawing">
            <Route />
            <strong>{recording ? "Recording…" : valid ? describe(shown) : "Draw on the playmat"}</strong>
            <p>{!valid || recording ? "Drag a rover to show the path. Hold still to add a pause."
              : "Preview your drawing or drag again to redraw."}</p>
          </div>
        ) : (
          <div className="amount">
            <label className="row-heading">
              {turning ? "Angle" : "Distance"}
              <span><input type="number" min={-max} max={max} value={amount || ""}
                disabled={busy} onChange={e => setAmount(e.target.valueAsNumber)} />{turning ? "°" : "dots"}</span>
            </label>
            <input type="range" min={-max} max={max} step="1" value={amount} disabled={busy}
              aria-label={turning ? "Turn angle" : "Travel distance"} onChange={e => setAmount(e.target.valueAsNumber)}
              style={{ backgroundSize: `${(amount + max) / (2 * max) * 100}% 100%` }} />
            <div className="row-heading"><span>{turning ? "Left" : "Backward"}</span><span>{turning ? "Right" : "Forward"}</span></div>
            <p>{turning ? "Drag the ring on the mat or set an angle to turn in place." : "Drag the rover along its heading or set the distance above."}</p>
          </div>
        )}
        <label className="name">Movement name
          <input type="text" maxLength={40} value={movement.name} disabled={busy} placeholder={suggested}
            onChange={e => story.changeDraft({ original, movement: { ...movement, name: e.target.value } })} />
        </label>
        <p>A name like “Sneak” or “Look around” tells the AI when to use it.</p>
      </div>
      <div className="performance">
        {story.error && <p className="story-error" role="alert">{story.error}</p>}
        <div className="edit-actions">
          <button className="reset" disabled={busy || !valid} onClick={() => story.tryMove(movement)}><Play />Preview</button>
          <button className="move" disabled={busy || !valid} onClick={() => story.save({ ...movement, name })}>
            {original ? "Save changes" : "Save movement"}
          </button>
        </div>
      </div>
    </>
  )
}

function LibraryList({ story }: { story: Story }) {
  if (!story.library.length) return (
    <div className="empty-library">
      <strong>Teach your first movement</strong>
      <p>Choose a movement or draw a path on the mat.</p>
      <div className="types">
        {types.map(({ kind, title, icon: Icon }) => (
          <button key={kind} disabled={story.busy} onClick={() => story.changeDraft({ movement: blankMovement(kind) })}>
            <Icon />{title}
          </button>
        ))}
      </div>
    </div>
  )
  return (
    <ul className="library scroll" aria-label="Taught movements">
      {story.library.map(m => {
        const Icon = types.find(type => type.kind === m.kind)!.icon
        return (
          <li key={m.name}>
            <button className="edit" aria-label={`Edit ${m.name}`} disabled={story.busy}
              onClick={() => story.changeDraft({ original: m, movement: m })}>
              <Icon /><span><strong>{m.name}</strong><small>{describe(m)}</small></span>
            </button>
            <button className="icon" aria-label={`Preview ${m.name}`} title="Preview on selected rover"
              disabled={story.busy} onClick={() => story.tryMove(m)}><Play /></button>
            <button className="icon" aria-label={`Remove ${m.name}`} title="Remove movement"
              disabled={story.busy} onClick={() => story.remove(m)}><Trash2 /></button>
          </li>
        )
      })}
    </ul>
  )
}

const visitLabels = { arrive: "To", approach: "Toward", pass: "Past", stay: "At", leave: "From", face: "Facing" }

export function ActionLabel({ beat, step, landmarks }: { beat: StoryBeat; step?: number; landmarks?: readonly string[] }) {
  return (
    <strong className={`actor rover-${beat.rover}`}>
      Rover {beat.rover} · {beat.primitives.map((name, i) => (
        <Fragment key={i}>
          {i > 0 && " → "}<span aria-current={i === step ? "step" : undefined}>{name}</span>
        </Fragment>
      ))}
      {beat.visit && landmarks && <small className="visit"><MapPin />
        {visitLabels[beat.visit.relation]} {landmarks[beat.visit.zone]}
      </small>}
    </strong>
  )
}

function StoryLog({ story }: { story: Story }) {
  const { history, step, landmarks } = story
  const current = story.run?.beat
  const list = useRef<HTMLOListElement>(null)
  useEffect(() => {
    if (list.current) list.current.scrollTop = list.current.scrollHeight
  }, [history, current])
  const beats = current ? [...history, current] : history
  if (!beats.length) return <p>The AI is choosing how to begin…</p>
  return (
    <ol className="log scroll" ref={list} aria-label="Story so far">
      {beats.map((beat, i) => (
        <li key={i} aria-current={beat === current ? "step" : undefined}>
          <ActionLabel beat={beat} step={beat === current ? step : undefined} landmarks={landmarks} />
          <p>{beat.narration}</p>
        </li>
      ))}
    </ol>
  )
}

export function StoryPanel({ story, stop }: { story: Story; stop: () => void }) {
  const { library, history, run, busy, error } = story
  const [showLog, setShowLog] = useState(false)
  const reading = !!run || (showLog && history.length > 0)

  if (story.draft) return <div className="panel story"><MovementEditor story={story} /></div>

  return (
    <div className="panel story">
      <div className="script">
        <div className="row-heading">
          <h3>{story.isFarm ? <Music2 /> : <Feather />}
            <label htmlFor="story">{story.isFarm ? "Old MacDonald’s farm" : "Story opening"}</label>
          </h3>
          {!story.isFarm && <button className="tool" disabled={busy} onClick={() => story.edit(farmRhyme)}>
            <Music2 />Farm rhyme
          </button>}
        </div>
        <textarea id="story" maxLength={1500} value={story.text} readOnly={busy}
          onChange={e => story.edit(e.target.value)} placeholder="Write your own opening or use the farm rhyme…" />
      </div>
      <div className="collection">
        <div className="row-heading">
          {reading ? <h3><BookOpen />Story so far</h3> : <h3><Library />Movements <span>{library.length}</span></h3>}
          {reading ? <button className="tool" disabled={!!run} onClick={() => setShowLog(false)}>Movements</button>
            : !!library.length && <button className="tool" disabled={busy}
                onClick={() => story.changeDraft({ movement: blankMovement("move") })}><Plus />Teach</button>}
        </div>
        {reading ? <StoryLog story={story} /> : <LibraryList story={story} />}
        {!reading && !!history.length && <button className="tool" onClick={() => setShowLog(true)}><BookOpen />Story so far</button>}
      </div>
      <div className="performance">
        <div role="status">
          {run ? <p className="thinking">{!run.beat && <LoaderCircle />}
            {run.beat ? "Playing" : "Choosing"} {story.isFarm ? "verse" : "action"} {run.number} of {beatsPerPlay}
            {run.beat && story.step !== undefined && ` · Step ${story.step + 1} of ${run.beat.primitives.length}`}</p>
            : error ? <p className="story-error">{error}</p>
            : library.length === 1 ? <p>{history.length
                ? "Teach another movement for variety, or continue with this one."
                : "Teach a second movement so the AI can combine them."}</p>
            : story.isFarm ? <p>Each animal takes a turn dancing with your moves. Sing along with E-I-E-I-O!</p>
            : <p>The AI combines your movements to perform up to {beatsPerPlay} story actions.</p>}
        </div>
        {run ? <button className="move cancel" onClick={stop}><Square fill="currentColor" />Stop story</button>
          : <button className="move" disabled={!story.canPlay} onClick={() => { setShowLog(true); story.play() }}>
            <Sparkles />{history.length ? "Continue story" : "Play story"}
          </button>}
      </div>
    </div>
  )
}
