import { Fragment, useEffect, useRef } from "react"
import { CornerDownLeft, Feather, LoaderCircle, MessageCircleMore, Move, Send, Sparkles, X } from "lucide-react"
import type { StoryInput, StoryReply } from "@casting-cubes/contracts"
import { RoverBody } from "./Playmat"
import { mat, type Rover } from "./simulation"
import type { useStory } from "./useStory"

type Line = StoryReply["dialogue"][number]

export function SpeechBubble({ line, rovers }: { line: Line; rovers: Rover[] }) {
  const rover = rovers.find(r => r.id === line.rover)!
  const other = rovers.find(r => r.id !== line.rover)!
  const x = 100 * (rover.x - mat.x) / mat.width
  const y = 100 * (rover.y - mat.y) / mat.height
  // When there's room on either side, leave the other actor visible.
  const above = y > 62 || (y >= 42 && rover.y <= other.y)
  const position = {
    "--x": x + "%",
    ...(above ? { bottom: (110 - y) + "%" } : { top: (y + 15) + "%" }),
  }
  return (
    <div className={`speech rover-${line.rover}`} data-above={above} style={position}>
      <span>{line.text}</span>
    </div>
  )
}

function Opening({ start }: { start: (text: string) => void }) {
  return (
    <div className="opening">
      <div className="duo" aria-hidden="true">
        <svg className="rover-1" viewBox="-14 -14 28 28"><RoverBody /></svg>
        <MessageCircleMore />
        <svg className="rover-2" viewBox="-14 -14 28 28"><RoverBody /></svg>
      </div>
      <h3>What happens first?</h3>
      <p>Move a rover, set the scene, or speak as a character. Your AI co-writer takes the next turn.</p>
      <button type="button" className="starter" onClick={() => start("A tiny door appears in the fog. Only Rover 2 can hear the knocking.")}>
        <Sparkles />Try a story starter
      </button>
    </div>
  )
}

function Dialogue({ rover, text }: { rover: number; text: string }) {
  return <p className={`line rover-${rover}`}><b>Rover {rover}</b> “{text}”</p>
}

function Moves({ moves }: { moves: StoryInput["moves"] }) {
  return moves.map(move => (
    <div className="stage-direction" key={move.rover}>
      <Move />Rover {move.rover} · ({move.from.x}, {move.from.y}) → ({move.to.x}, {move.to.y})
    </div>
  ))
}

function Contribution({ human }: { human: StoryInput }) {
  return (
    <article>
      <strong>You</strong>
      {human.text && (human.speaker === "Narrator"
        ? <p>{human.text}</p>
        : <Dialogue rover={human.speaker === "Rover 1" ? 1 : 2} text={human.text} />)}
      <Moves moves={human.moves} />
    </article>
  )
}

export function StoryPanel({ story, moving }: { story: ReturnType<typeof useStory>; moving: boolean }) {
  const { history, human, pending, error, text, setText, setSpeaker } = story
  const log = useRef<HTMLDivElement>(null)
  const input = useRef<HTMLTextAreaElement>(null)
  useEffect(() => {
    if (log.current) log.current.scrollTop = log.current.scrollHeight
  }, [history, pending, error])

  return (
    <div className="panel story">
      <div className="transcript" ref={log} role="log" aria-label="Story so far">
        {!history.length && !pending && <Opening start={value => {
          setSpeaker("Narrator")
          setText(value)
          input.current?.focus()
        }} />}
        {history.map(({ human, reply }, i) => (
          <Fragment key={i}>
            <Contribution human={human} />
            <article className="reply">
              <strong><Sparkles />AI co-writer</strong>
              <p>{reply.narration}</p>
              {reply.dialogue.map((line, j) => <Dialogue key={j} {...line} />)}
            </article>
          </Fragment>
        ))}
        {pending && <>
          <Contribution human={human} />
          <div className="thinking"><LoaderCircle />Writing the next beat…</div>
        </>}
      </div>
      <form onSubmit={event => { event.preventDefault(); void story.submit() }}>
        {error && <div className="story-error" role="alert">{error}</div>}
        {!pending && <Moves moves={human.moves} />}
        <div className="speakers" role="group" aria-label="Write as">
          {(["Narrator", "Rover 1", "Rover 2"] as const).map((speaker, i) => (
            <button type="button" key={speaker} className={`rover-${i}`} disabled={!!pending}
              aria-pressed={human.speaker === speaker} onClick={() => { setSpeaker(speaker); input.current?.focus() }}>
              {i === 0 && <Feather />}{speaker}
            </button>
          ))}
        </div>
        <textarea ref={input} maxLength={1500} aria-label="Your turn" readOnly={!!pending}
          value={pending ? "" : text} onChange={e => setText(e.target.value)}
          placeholder={pending ? "Waiting for your co-writer…" : human.speaker !== "Narrator"
            ? `What does ${human.speaker} say?` : history.length ? "What happens next?" : "Set the scene…"}
          onKeyDown={event => {
            if (event.key === "Enter" && !event.shiftKey && !event.nativeEvent.isComposing) {
              event.preventDefault()
              if (!event.repeat) void story.submit()
            }
          }} />
        {pending
          ? <button type="button" className="move cancel" onClick={story.cancel}><X />Cancel turn</button>
          : <button className="move" disabled={!story.canSend}><Send />{moving ? "Rovers moving…" : "Send turn"}
              <CornerDownLeft className="enter" />
            </button>}
      </form>
    </div>
  )
}
