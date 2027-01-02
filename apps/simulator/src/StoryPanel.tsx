import { Fragment, useEffect, useRef, useState } from "react"
import {
  ArrowUp, BookOpen, Download, Feather, Library, LoaderCircle, MapPin, Pencil, Play, Plus, Wheat,
  RotateCcw, RotateCw, Route, Sparkles, Square, Trash2, Users, X,
} from "lucide-react"
import { storyTurns, type Primitive, type StoryBeat } from "@casting-cubes/contracts"
import { Effect, Result } from "effect"
import { client } from "./client"
import { movementNames } from "./movementNames"
import { blankMovement, describe, farmFable, taughtMovements, type useStory } from "./useStory"

type Story = ReturnType<typeof useStory>

const types = [
  { kind: "move", title: "Move", icon: ArrowUp },
  { kind: "turn", title: "Rotate", icon: RotateCw },
  { kind: "path", title: "Draw", icon: Route },
] as const

function MovementEditor({ story }: { story: Story }) {
  const { draft, busy, recording, library } = story
  const { original, movement, ideas } = draft!
  const shown = recording ?? movement
  const { defaultName, suggestions } = movementNames(movement, library, original, ideas)
  const name = movement.name.trim() || defaultName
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
            <p>{!valid || recording ? "Drag the cube itself. Hold still to pause. Slight wobbles on straight paths are smoothed."
              : "Preview your drawing or drag the cube again to redraw."}</p>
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
            <p>{turning ? "Drag the round handle around the cube to turn in place, or set the angle above." : "Drag the rover along its heading or set the distance above."}</p>
          </div>
        )}
        <div className="name">
          <div className="row-heading">
            <label htmlFor="movement-name">Movement name</label>
            <button type="button" className={story.naming ? "tool thinking" : "tool"}
              disabled={busy || !valid || story.naming} onClick={() => story.suggestNames(defaultName, suggestions)}>
              {story.naming ? <><LoaderCircle />Thinking…</> : <><Sparkles />{ideas ? "More AI ideas" : "Suggest with AI"}</>}
            </button>
          </div>
          <input id="movement-name" type="text" maxLength={40} value={movement.name} disabled={busy}
            placeholder={defaultName ?? "Name this path"} onChange={e => story.rename(e.target.value)} />
          {suggestions.length > 0 && <div className="name-ideas" role="group" aria-label="Suggested movement names" aria-live="polite">
            {suggestions.map(idea => (
              <button key={idea} type="button" disabled={busy} aria-pressed={movement.name === idea}
                onClick={() => story.rename(idea)}>{idea}</button>
            ))}
          </div>}
          <p>{suggestions.length ? "Pick a suggestion or type your own to guide the story."
            : "Draw a path to get name suggestions."}</p>
        </div>
      </div>
      <div className="performance">
        {story.error && <p className="story-error" role="alert">{story.error}</p>}
        <div className="edit-actions">
          <button className="reset" disabled={busy || !valid} onClick={() => story.tryMove(movement)}><Play />Preview</button>
          <button className="move" disabled={busy || !valid} onClick={() => story.save(movement.name === name ? movement : { ...movement, name })}>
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
      <p>Choose a movement below or add six editable presets to start playing.</p>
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
const proximityLabels = {
  meet: "Met", part: "Parted from", pass: "Passed by", near: "Near",
  closer: "Closer to", farther: "Farther from", apart: "Far from",
}

export function ActionLabel({ beat, story }: { beat: StoryBeat; story: Story }) {
  return <div className="actors">
    {beat.actions.map(({ rover, primitives, departure, visit, proximity }) => {
      const step = beat === story.playing ? story.stepFor(rover) : undefined
      const role = story.roleFor(rover)
      return (
        <strong key={rover} className={`actor rover-${rover}`}>
          Rover {rover}{role && ` · ${role}`} · {primitives.map((name, i) => (
            <Fragment key={i}>
              {i > 0 && " → "}<span aria-current={i === step ? "step" : undefined}>{name}</span>
            </Fragment>
          ))}
          {(departure !== undefined || visit) && <small className="visit"><MapPin />
            {departure !== undefined && `From ${story.landmarks[departure]}`}
            {departure !== undefined && visit && " · "}
            {visit && `${visitLabels[visit.relation]} ${story.landmarks[visit.zone]}`}
          </small>}
          {proximity && <small className="visit"><Users />
            {proximityLabels[proximity.relation]} {story.roleFor(proximity.other) ?? `Rover ${proximity.other}`}
          </small>}
        </strong>
      )
    })}
  </div>
}

function StoryLog({ story }: { story: Story }) {
  const { history } = story
  const current = story.playing
  const upcoming = story.ready?.beat
  const list = useRef<HTMLOListElement>(null)
  useEffect(() => {
    if (list.current) list.current.scrollTop = list.current.scrollHeight
  }, [history, current, upcoming])
  const beats = current ? [...history, current] : history
  if (!beats.length && !upcoming) return <p>The AI is choosing how to begin…</p>
  return (
    <ol className="log scroll" ref={list} aria-label="Story so far">
      {beats.map((beat, i) => (
        <li key={i} aria-current={beat === current ? "step" : undefined}>
          <small className="turn-number">Turn {i + 1}
            {beat.gateSignal && beat.change && ` · ${story.roleFor(beat.change.actor)} chose to ${beat.gateSignal.toLowerCase()}`}
            {i + 1 === storyTurns && story.finished && " · The end"}</small>
          <ActionLabel beat={beat} story={story} />
          <p>{beat.narration}</p>
        </li>
      ))}
      {upcoming && <li className="upcoming">
        <small className="turn-number">Up next · Turn {history.length + 1}</small>
        <p>{upcoming.narration}</p>
      </li>}
    </ol>
  )
}

function ShareSetup({ story }: { story: Story }) {
  const [message, setMessage] = useState("")
  const [sending, setSending] = useState(false)
  const { text, isFarm, zones } = story
  useEffect(() => { setMessage("") }, [text, zones, story.library])

  async function share() {
    const library = taughtMovements(story.library)
    if (library.length > 12) {
      setMessage("Choose up to 12 movements for XR.")
      return
    }
    setSending(true)
    const payload = { story: text.trim(), farm: isFarm, zones, library }
    const result = await Effect.runPromise(client.story.shareSetup({ payload }).pipe(
      Effect.timeout("5 seconds"), Effect.result,
    ))
    setSending(false)
    setMessage(Result.isSuccess(result) ? "On XR, teach a move, then choose Setup → Load browser."
      : result.failure._tag === "StoryError" ? result.failure.message : "Can’t share. Check the server.")
  }

  return <div className="row-heading">
    <button className="tool" onClick={share} disabled={story.busy || sending || !text.trim() || story.needsGate}
      title="Share the opening, landmarks and taught movements. Presets stay in the browser.">
      {sending ? "Sharing…" : "Share with XR"}
    </button>
    <p role="status">{message}</p>
  </div>
}

function PerformerPicker({ story }: { story: Story }) {
  const { performers, rovers, busy, setPerformers: choose } = story
  return (
    <div className="performers" role="group" aria-label="Rovers for the next turn">
      <button disabled={busy} aria-pressed={!performers.length} onClick={() => { if (performers.length) choose([]) }}>Auto</button>
      {rovers.map(({ id }) => {
        const active = performers.includes(id)
        const role = story.roleFor(id)
        const label = `Rover ${id}${role ? ` · ${role}` : ""}`
        return <button key={id} className={`rover-${id}`} disabled={busy} aria-pressed={active}
          aria-label={label} title={label} onClick={() => choose(active ? performers.filter(n => n !== id) : [...performers, id])}>
          {id}{role && rovers.length <= 3 && <span>{role}</span>}
        </button>
      })}
    </div>
  )
}

export function StoryPanel({ story, stop, reset }: { story: Story; stop: () => void; reset: () => void }) {
  const { library, history, log, playing, loading, ready, busy, error, turnError, stopped, finished } = story
  const [showLog, setShowLog] = useState(false)
  const reading = !!playing || (showLog && (loading || ready || history.length > 0))
  const turn = `Turn ${history.length + 1} of ${storyTurns}`

  function advance() {
    setShowLog(true)
    if (turnError || stopped) story.retry()
    else if (reading) story.play()
  }

  if (story.draft) return <div className="panel story"><MovementEditor story={story} /></div>

  return (
    <div className="panel story">
      <div className="script">
        <div className="row-heading">
          <h3>{story.isFarm ? <Wheat /> : <Feather />}
            <label htmlFor="story">{story.isFarm ? "Old MacDonald’s farm" : "Story opening"}</label>
          </h3>
          {!story.isFarm && <button className="tool" disabled={busy} onClick={() => story.edit(farmFable)}>
            <Wheat />Farm fable
          </button>}
        </div>
        <textarea id="story" maxLength={1500} value={story.text} readOnly={busy}
          onChange={e => story.edit(e.target.value)} placeholder="Write your own opening or use the farm fable…" />
        {story.isFarm && <div className="roll-call" aria-live="polite">
          <div className="row-heading">
            <span>Gate · {story.reached} of {story.rovers.length} arrived</span>
            <b>{story.reached === story.rovers.length ? "All arrived"
              : finished ? "Time’s up" : `${story.roleFor(story.reached + 1)} next`}</b>
          </div>
          <ol aria-label="Gate order">
            {story.rovers.map(({ id }, i) =>
              <li key={id} aria-current={i === story.reached ? "step" : undefined}>
                {i < story.reached && "✓ "}{story.roleFor(id)}
              </li>)}
          </ol>
        </div>}
      </div>
      <div className="collection">
        <div className="row-heading">
          {reading ? <h3><BookOpen />Story so far</h3> : <h3><Library />Movements <span>{library.length}</span></h3>}
          {reading ? <button className="tool" disabled={busy} onClick={() => setShowLog(false)}>Movements</button>
            : <div className="library-tools">
              {!!story.availablePresets.length && <button className="tool" disabled={busy} onClick={story.addPresets}
                title={story.availablePresets.map(m => m.name).join(", ")}>Add presets</button>}
              {!!library.length && <button className="tool" disabled={busy}
                onClick={() => story.changeDraft({ movement: blankMovement("move") })}><Plus />Teach</button>}
            </div>}
        </div>
        {reading ? <StoryLog story={story} /> : <LibraryList story={story} />}
        {reading && !playing && log.file && (
          <div className="row-heading">
            <p role="status" title={`logs/stories/${log.file.filename}`}
              className={log.status === "failed" ? "story-error" : undefined}>
              {log.status === "saved" ? "Saved in logs/stories" : log.status === "failed" ? "Autosave failed" : "Saving log…"}
            </p>
            <button className="tool" onClick={log.download}><Download />Download log</button>
          </div>
        )}
        {!reading && <ShareSetup story={story} />}
        {!reading && !!history.length && !ready && <button className="tool" onClick={() => setShowLog(true)}><BookOpen />Story so far</button>}
      </div>
      <div className="performance">
        <div role="status">
          {playing ? <p className="thinking">{turn} · Playing
            {playing.actions.length > 1 && ` · ${playing.actions.length} rovers`}</p>
            : turnError || error ? <p className="story-error">{turnError ?? error}</p>
            : loading ? <p className="thinking"><LoaderCircle />{turn} · Loading cue…</p>
            : ready ? <p className="thinking">{turn} · {reading ? "Ready" : "Proceed to read the cue"}{ready.repeatsLast && " · Only the last move fits. Next repeats it."}</p>
            : finished ? <p className="ending"><strong>The end</strong> · {storyTurns} of {storyTurns} turns complete</p>
            : !story.text.trim() ? <p>Write an opening or choose Farm fable.</p>
            : story.needsGate ? <p>Place the Gate on the mat to play the farm story.</p>
            : !library.length ? <p>Teach a movement, then cue one turn at a time.</p>
            : stopped ? <p>Story stopped. Resume to load a new cue.</p>
            : <p>{turn} · Pick who moves together.</p>}
        </div>
        {!finished && !!library.length && <PerformerPicker story={story} />}
        {finished ? <button className="move" disabled={busy} onClick={reset}><RotateCcw />Start over</button>
          : <div className="edit-actions">
            <button className="move" disabled={!story.canCue || loading} onClick={advance}>
              {turnError ? <><RotateCw />Retry</> : stopped ? <><RotateCw />Resume</>
                : reading ? <><Play />Next</> : <><BookOpen />Proceed</>}
            </button>
            <button className="reset" disabled={!playing && !loading && !ready} onClick={stop}>
              <Square fill="currentColor" />Stop story
            </button>
          </div>}
      </div>
    </div>
  )
}
