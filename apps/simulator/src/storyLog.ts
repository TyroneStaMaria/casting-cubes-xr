import {
  gateProgress, storyTurns, type Primitive, type StoryBeat,
  type StoryLog, type StoryResult, type SimulatorState, type Visit,
} from "@casting-cubes/contracts"
import { Effect, Result } from "effect"
import { useRef, useState } from "react"
import { client } from "./client"
import type { Zone } from "@casting-cubes/story/landmarks"
import type { Pose } from "@casting-cubes/story/motion"

export type PlayingTurn = StoryResult & { start: SimulatorState }
type Review = {
  opening: string
  turn: PlayingTurn
  history: StoryBeat[]
  end: SimulatorState
  roleFor: (id: number) => string | undefined
  library: Primitive[]
  describe: (movement: Primitive) => string
  landmarks: readonly string[]
  purposes?: readonly string[]
  zones: Zone[]
  goal?: Visit["zone"]
  manual: boolean
  speed: number
}

function pose({ x, y, heading }: Pose) {
  return `(${x}, ${y}, ${heading}°)`
}

// Freeze the names, movement definitions and board as they were during this turn.
function appendTurn(previous: StoryLog | undefined, review: Review): StoryLog {
  const { opening, turn, history, end, roleFor, library, describe, landmarks, purposes, zones, goal, manual, speed } = review
  const { start, actions, narration, plot, change, model, usage } = turn
  const movements = new Map(library.map(m => [m.name, m]))
  const describeStep = (name: string) => `${name} (${describe(movements.get(name)!)})`
  const time = new Date().toISOString()
  const filename = previous?.filename ?? `story-${time.replaceAll(":", "-")}.md`
  const lines = [
    previous?.markdown ?? `# Casting Cubes\n\n## Opening\n\n${opening}\n`,
    `## Turn ${history.length} of ${storyTurns} · ${actions.length === 1 ? "Solo" : `${actions.length} together`}`,
    "", narration, "",
  ]
  for (const { rover, primitives, departure, visit, proximity, witnesses } of actions) {
    const from = start.rovers.find(r => r.id === rover)!
    const to = end.rovers.find(r => r.id === rover)!
    const role = roleFor(rover)
    const left = departure === undefined ? "" : ` · leave · ${landmarks[departure]}`
    lines.push(`- **Rover ${rover}${role ? ` · ${role}` : ""}** — ${primitives.map(describeStep).join(" → ")}`,
      `  - ${pose(from)} → ${pose(to)}${left}${visit ? ` · ${visit.relation} · ${landmarks[visit.zone]}` : ""}`)
    if (proximity) {
      const { other, relation, before, closest, after, sharedPlace } = proximity
      const partner = roleFor(other) ?? `Rover ${other}`
      const place = sharedPlace === undefined ? "" : ` · together at ${landmarks[sharedPlace]}`
      lines.push(`  - Distance to ${partner} · ${relation} · start ${before}, closest ${closest}, end ${after} dots${place}`)
    }
    if (witnesses?.length) {
      const heard = turn.words && change.actor === rover && change.other !== null && witnesses.includes(change.other)
        ? ` · Heard words · ${roleFor(change.other)}` : ""
      lines.push(`  - Saw movement · ${witnesses.map(roleFor).join(", ")}${heard}`)
    }
  }
  const places = zones.map(z => `${landmarks[z.id]} (${z.x}, ${z.y})${purposes ? ` · ${purposes[z.id]}` : ""}`).join(", ")
  lines.push("", [
    manual ? "Selected performers" : "Auto", goal !== undefined && `Target · ${landmarks[goal]}`,
    `${speed} dots/s`, places,
  ].filter(Boolean).join(" · "), "", [
    time, model, usage && `${usage.calls} calls · ${usage.input} input tokens · ${usage.output} output tokens`,
  ].filter(Boolean).join(" · "), "")
  if (plot) lines.push(`**Fable outline** — ${plot}`, "")
  if (turn.gateSignal) lines.push(`**Signal chosen** · ${roleFor(change.actor)} · ${turn.gateSignal}`, "")
  if (change) {
    const listener = change.other === null ? "" : ` → ${roleFor(change.other)}`
    lines.push(`**Decision** · ${roleFor(change.actor)}${listener}`,
      `- Motive · ${change.motive}`, `- ${change.kind === "invitation" ? "Invitation" : "Deed"} · ${change.deed}`, `- Effect · ${change.effect}`)
    if (change.cost) lines.push(`- Gave up · ${change.cost}`)
    lines.push(`- Still unresolved · ${change.open || "Nothing"}`, "")
  }
  for (const name of new Set(actions.flatMap(a => a.primitives))) {
    const m = movements.get(name)!
    if (m.kind !== "path") continue
    const samples = m.samples.map(p => [p.x, p.y, p.ms])
    lines.push(`Taught path **${name}** (forward, right, ms) \`${JSON.stringify(samples)}\``, "")
  }
  if (history.length === storyTurns) {
    const solo = history.filter(b => b.actions.length === 1).length
    const counts = new Map<string, number>()
    for (const name of history.flatMap(b => b.actions.flatMap(a => a.primitives))) {
      counts.set(name, (counts.get(name) ?? 0) + 1)
    }
    lines.push("## Review", "", `${solo} solo turns · ${history.length - solo} shared turns`, "",
      ...Array.from(counts, ([name, count]) => `- ${name} × ${count}`), "")
    if (history.some(beat => beat.gateSignal)) {
      const reached = gateProgress(end.rovers, history).arrived.map(r => roleFor(r.id))
      lines.push(`**Gate arrivals** · ${reached.length} of ${end.rovers.length} · ${reached.join(" → ") || "None"}`, "")
    }
  }
  return { filename, markdown: lines.join("\n") }
}

export function useStoryLog() {
  const [log, setLog] = useState<{ file: StoryLog; status: "saving" | "saved" | "failed" }>()
  const pending = useRef(Promise.resolve())

  function record(review: Review) {
    const next = appendTurn(log?.file, review)
    setLog({ file: next, status: "saving" })
    // Keep writes in order, independent of Stop and the next story request.
    pending.current = pending.current.then(async () => {
      const result = await Effect.runPromise(client.story.saveLog({ payload: next }).pipe(
        Effect.timeout("5 seconds"), Effect.result,
      ))
      setLog(current => current?.file === next
        ? { file: next, status: Result.isSuccess(result) ? "saved" : "failed" }
        : current)
    })
  }

  function download() {
    if (!log) return
    const { file } = log
    const link = document.createElement("a")
    link.download = file.filename
    link.href = URL.createObjectURL(new Blob([file.markdown], { type: "text/markdown;charset=utf-8" }))
    link.click()
    setTimeout(() => URL.revokeObjectURL(link.href), 1000)
  }

  return { ...log, record, download, clear: () => setLog(undefined) }
}
