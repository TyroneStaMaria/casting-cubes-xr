import {
  encounterRange, farmAnimals, farmGate, gateProgress, maxRobots, maxSteps, minRobots, signalTurn, storyTurns,
  type Primitive, type Proximity, type SimulatorState, type StoryBeat, type StoryChange, type StoryRequest, type Visit,
} from "@casting-cubes/contracts"
import { crossedZones, distanceToPlace, facesPlace, placeAt, visitFor, zoneSize, type Zone } from "./landmarks.ts"
import { poseAt, signedTurn, trace, type Pose } from "./motion.ts"
import { clearance, closestPass, passing, routeAround } from "./routing.ts"

// Simple Position ID mat, in the same dots as the Unity Playground scene.
export const mat = { x: 98, y: 142, width: 304, height: 216, margin: 22 }
export const limits = {
  x: { min: mat.x + mat.margin, max: mat.x + mat.width - mat.margin },
  y: { min: mat.y + mat.margin, max: mat.y + mat.height - mat.margin },
}

export type Point = { x: number; y: number }
export type Rover = SimulatorState["rovers"][number] & {
  target: Point
  motion?: { path: Pose[]; progress: number; ends: number[] }
}

export function snapshot(rovers: Rover[]): SimulatorState {
  return {
    mat,
    rovers: rovers.map(({ id, x, y, heading, status }) => ({
      id, x: Math.round(x), y: Math.round(y), heading: Math.round(heading) % 360, status,
    })),
  }
}

// More than two clearances apart, so an existing rover can occupy at most one spot.
const starts = [
  { x: 215, y: 298 }, { x: 285, y: 298 },
  { x: 150, y: 250 }, { x: 350, y: 250 },
  // Keep the approach to the far end clear for the farm Gate.
  { x: 150, y: 180 }, { x: 350, y: 180 },
]

export function resizeRovers(rovers: Rover[], count: number): Rover[] {
  if (!Number.isInteger(count) || count < minRobots || count > maxRobots) return rovers
  const next = rovers.slice(0, count)
  while (next.length < count) {
    const id = next.length + 1
    const { x, y } = starts.find(point => !occupied(next, id, point))!
    const target = id === 1 ? { x: 174, y: 205 } : id === 2 ? { x: 326, y: 205 } : bounded(x, y - 35)
    next.push({ id, x, y, heading: 270, status: "Idle", target })
  }
  return next
}

export function distance(a: Point, b: Point) {
  return Math.hypot(a.x - b.x, a.y - b.y)
}

// Mat headings increase clockwise, with zero pointing to the right.
function heading(from: Point, to: Point) {
  const angle = Math.atan2(to.y - from.y, to.x - from.x) * 180 / Math.PI
  return (angle + 360) % 360
}

export function bounded(x: number, y: number): Point {
  return {
    x: Math.round(Math.max(limits.x.min, Math.min(x, limits.x.max))),
    y: Math.round(Math.max(limits.y.min, Math.min(y, limits.y.max))),
  }
}

export function positionZone(id: Zone["id"], { x, y }: Point, farm = false): Zone {
  const halfWidth = zoneSize.width / 2
  const halfHeight = zoneSize.height / 2
  return {
    id,
    x: Math.round(Math.max(limits.x.min + halfWidth, Math.min(x, limits.x.max - halfWidth))),
    y: farm && id === farmGate ? limits.y.min + halfHeight
      : Math.round(Math.max(limits.y.min + halfHeight, Math.min(y, limits.y.max - halfHeight))),
  }
}

export function inside({ x, y }: Point) {
  return x >= limits.x.min && x <= limits.x.max && y >= limits.y.min && y <= limits.y.max
}

export function onMat(point: Point) {
  return Number.isInteger(point.x) && Number.isInteger(point.y) && inside(point)
}

// Approximate each cube by its turning circle, including the corners.
export function occupied(rovers: Rover[], id: number, point: Point) {
  return rovers.some(other => other.id !== id && distance(point, other) < clearance)
}

function finish(rover: Rover, status: Rover["status"]): Rover {
  if (!rover.motion) return { ...rover, status }
  return { ...rover, status, motion: undefined, target: bounded(rover.x, rover.y) }
}

export function stopAll(rovers: Rover[]) {
  return rovers.map(r => r.status === "Moving" ? finish(r, "Stopped") : r)
}

// Only story choices and playback adapt the demonstration to other rovers.
function planMovement(rovers: Rover[], id: number, start: Pose, movement: Primitive) {
  const { members } = movement
  if (members?.length) {
    // A detour for one member would break the formation. The group moves as
    // taught or stays put. Moving peers are checked together below.
    const path = trace(start, movement)
    if (!path.every(inside) || rovers.some(r => !members.includes(r.id) && closestPass(path, [r]) < clearance)) return
    return path
  }
  const obstacles = rovers.filter(other => other.id !== id)
  return routeAround(trace(start, movement), obstacles, inside, movement.kind === "move" && movement.dots < 0)
}

export function sameSequence(a: readonly string[], b: readonly string[]) {
  return a.length === b.length && a.every((name, i) => name === b[i])
}

type Choice = StoryRequest["choices"][number][number]
type Candidate = Choice & { segments: Pose[][] }
type Plan = { action: Choice; motion: NonNullable<Rover["motion"]> }

// Only join the routed segments for candidates we actually consider playing.
function plan({ segments, ...action }: Candidate): Plan {
  const path = [...segments[0]]
  const ends = [path.length - 1]
  for (const segment of segments.slice(1)) {
    for (let i = 1; i < segment.length; i++) path.push(segment[i])
    ends.push(path.length - 1)
  }
  return { action, motion: { path, ends, progress: 0 } }
}

function sample<T>(items: T[], limit: number) {
  return items.length <= limit ? items
    : Array.from({ length: limit }, (_, i) => items[Math.floor(i * items.length / limit)])
}

// Try matching steps and independent replies. Keep a tighter safe fit only if
// there's no way for this performer to join with the usual passing margin.
function join(group: Plan[], options: Candidate[], offset: number) {
  const match = options.find(c => sameSequence(c.primitives, group[0].action.primitives))
  const start = offset % options.length
  const ordered = [...options.slice(start), ...options.slice(0, start)]
  if (match && offset % 2 === 0) ordered.unshift(match)
  let best: Plan | undefined
  let gap = clearance
  for (const candidate of ordered) {
    const partner = plan(candidate)
    const distance = Math.min(...group.map(p => closestPass(p.motion.path, partner.motion.path)))
    if (distance >= passing) return partner
    if (distance >= gap) {
      best = partner
      gap = distance
    }
  }
  return best
}

// Give the narrator one salient encounter, including a stationary listener.
// Measure the synchronized routes so a pass isn't mistaken for a reunion.
function encounter(group: Plan[], rovers: Rover[], zones: readonly Zone[], focus?: StoryChange, recent?: StoryChange) {
  const near = encounterRange
  const priority = { meet: 6, part: 6, pass: 5, near: 4, closer: 3, farther: 2, apart: 1 }
  let best: { plan: Plan; proximity: Proximity; score: number } | undefined
  const seen = new Set<number>()
  for (const plan of group) {
    seen.add(plan.action.rover)
    const a = plan.motion.path
    const place = placeAt(a.at(-1)!, zones)
    for (const other of rovers) {
      if (seen.has(other.id)) continue
      const b = group.find(p => p.action.rover === other.id)?.motion.path ?? [other]
      const before = distance(a[0], b[0])
      const after = distance(a.at(-1)!, b.at(-1)!)
      const closest = closestPass(a, b)
      const sharedPlace = place !== undefined && placeAt(b.at(-1)!, zones) === place ? place : undefined
      const relation = before > near && after <= near ? "meet"
        : before <= near && after > near ? "part"
        : before > near && after > near && closest <= near ? "pass"
        : after <= near ? "near"
        : before - after >= 15 ? "closer"
        : after - before >= 15 ? "farther"
        : sharedPlace !== undefined ? "near"
        : after >= 130 ? "apart" : undefined
      if (!relation) continue
      const involves = (change?: StoryChange) => change &&
        ((change.actor === plan.action.rover && change.other === other.id) ||
         (change.actor === other.id && change.other === plan.action.rover))
      const relevance = relation === "apart" ? 0 : involves(focus) ? 5 : involves(recent) ? 3 : 0
      const score = priority[relation] + relevance + (sharedPlace !== undefined ? 3 : 0)
      if (best && best.score >= score) continue
      best = { plan, score, proximity: {
        other: other.id, relation, sharedPlace,
        before: Math.round(before), closest: Math.round(closest), after: Math.round(after),
      } }
    }
  }
  return best
}

export function choicesFor(rovers: Rover[], library: readonly Primitive[], history: readonly StoryBeat[], farm = false,
  zones: readonly Zone[] = [], guidance?: StoryRequest["guidance"]) {
  const { goal, performers = [] } = guidance ?? {}
  const actors = performers.length ? rovers.filter(r => performers.includes(r.id)) : rovers
  const all: Candidate[] = []
  const towardGoal: Candidate[] = []
  const destinations = goal === undefined ? zones : zones.filter(z => z.id === goal)
  const gate = farm ? zones.find(z => z.id === farmGate) : undefined
  const { arrived, waiting } = gateProgress(rovers, history)
  const next = gate ? waiting[0]?.id : undefined
  const occupiedGate = gate && rovers.some(r => distanceToPlace(r, gate) === 0)
  const past = history.flatMap(beat => beat.actions)
  const focus = history[0]?.change
  const current = history.at(-1)?.change
  const openingAction = history[0]?.actions.find(a => a.rover === focus?.actor)
  const setting = openingAction?.departure ?? openingAction?.visit?.zone
  const central = (id: number) => focus?.actor === id || focus?.other === id
  const latest = new Map(past.map(action => [action.rover, action.visit]))
  const appearances = (id: number) => past.filter(action => action.rover === id).length
  function destination(id: number) {
    if (id === next) return farmGate
    if (central(id) && current?.open && setting !== undefined && zones.some(z => z.id === setting)) return setting
    const visit = latest.get(id)
    if (visit?.relation === "approach" || visit?.relation === "face") return visit.zone
    if (farm && !visit) return farmAnimals[id - 1].home
  }
  // Two names can teach the same motion. Keep both meanings for the AI, but count them once for variety.
  const shapes = new Map(library.map(({ name, ...motion }) => [name, JSON.stringify(motion)]))
  const shape = (name: string) => shapes.get(name) ?? name
  const solos = library.filter(m => !m.members?.length)
  const turns = new Map(solos.filter(m => m.kind === "turn").map(m => [m.name, m.degrees]))
  const singleTurns = new Set([0, ...Array.from(turns.values(), signedTurn)])

  // Each safe prefix is a possible action and the starting pose for the next step.
  function extend(rover: Rover, start: Pose, prefix: string[], crossed: readonly number[], segments: Pose[][]) {
    const previous = prefix.at(-1)
    const precedingTurn = previous && turns.get(previous)
    for (const movement of prefix.length ? solos : library) {
      const { members } = movement
      if (members?.length && (!members.includes(rover.id) || (performers.length && members.length !== performers.length))) continue
      if (previous && shape(movement.name) === shape(previous)) continue
      // A taught spin is intentional. Skip stacked turns that cancel or have a direct equivalent.
      if (precedingTurn && movement.kind === "turn" && singleTurns.has(signedTurn(precedingTurn + movement.degrees))) continue
      const path = planMovement(rovers, rover.id, start, movement)
      if (!path) continue
      const primitives = [...prefix, movement.name]
      const reached = crossedZones(crossed, path, zones)
      const finish = path[path.length - 1]
      const origin = placeAt(rover, zones)
      const at = placeAt(finish, zones)
      // A helper's route must stay outside, even in the middle of a drawing.
      // Clear an occupied gate on a separate turn before the next animal enters.
      if (gate && origin !== farmGate && reached.includes(farmGate) &&
          (rover.id !== next || occupiedGate || at !== farmGate)) continue
      const visit = visitFor(rover, finish, reached, zones, destination(rover.id))
      const { x, y, heading } = poseAt(path, path.length - 1)
      const end = { x: Math.round(x), y: Math.round(y), heading: Math.round(heading) % 360 }
      const route = [...segments, path]
      const departure = origin !== undefined && at !== origin ? origin : undefined
      const candidate = { rover: rover.id, primitives, end, visit, origin, departure, segments: route }
      all.push(candidate)
      if (goal !== undefined && (!gate || at !== farmGate || goal === farmGate)) {
        const target = visitFor(rover, finish, reached, destinations)
        if (target && target.relation !== "leave") towardGoal.push({ ...candidate, visit: target })
        else if (gate && goal === farmGate && departure === farmGate) towardGoal.push(candidate)
      }
      if (!members?.length && primitives.length < maxSteps) extend(rover, finish, primitives, reached, route)
    }
  }
  for (const rover of actors) extend(rover, rover, [], [], [])
  // A taught group is one complete action. Each member must independently
  // pass the mat and story rules, even when only the lead has a target.
  const formations = new Map<string, Candidate[]>()
  for (const move of library) {
    if (!move.members?.length) continue
    const parts = all.filter(c => c.primitives[0] === move.name)
    const complete = parts.length === move.members.length && parts.every((part, i) =>
      parts.slice(0, i).every(other => closestPass(part.segments[0], other.segments[0]) >= clearance))
    formations.set(move.name, complete ? parts : [])
  }
  // Prefer a real change of position over a sequence that undoes its own travel.
  // Keep individual gestures, loops, purposeful visits and the only safe route.
  function worthwhile(c: Candidate) {
    if (c.segments.length === 1 || c.departure !== undefined ||
        c.visit?.relation === "arrive" || c.visit?.relation === "pass") return true
    const net = distance(c.segments[0][0], c.segments.at(-1)!.at(-1)!)
    if (net >= 12) return true
    const travel = c.segments.reduce((sum, path) => sum + distance(path[0], path.at(-1)!), 0)
    return travel <= 2 * net
  }
  function preferProgress(options: Candidate[]) {
    const preferred = options.filter(worthwhile)
    return preferred.length ? preferred : options
  }
  let choices = goal === undefined ? all : towardGoal
  if (formations.size) choices = choices.filter(c => formations.get(c.primitives[0])?.length !== 0)
  // Keep safe, on-target group gestures on the menu even when the pacing
  // preferences favor a longer sequence of solo actions.
  const groupMoves = choices.filter(c => formations.has(c.primitives[0]))

  function preferChoice(test: (choice: Candidate) => boolean) {
    const preferred = choices.filter(test)
    if (preferred.length) choices = preferred
    return preferred.length > 0
  }
  const arrives = (c: Choice) => c.visit?.relation === "arrive" || c.visit?.relation === "stay"
  const travels = (c: Choice) => arrives(c) || c.visit?.relation === "pass" || c.visit?.relation === "approach"
  const entersGate = (c: Choice) => c.visit?.zone === farmGate && c.visit.relation === "arrive"

  if (gate && next && (goal === undefined || goal === farmGate)) {
    // Spread Auto arrivals through the story, leaving the last turn for the payoff.
    // A human can call the next animal sooner. Helpers can still act between arrivals.
    const due = history.length + 1 >= Math.floor((storyTurns - 1) * (arrived.length + 1) / rovers.length)
    if (occupiedGate) {
      if (preferChoice(c => c.departure === farmGate)) {
        preferChoice(c => waiting.every(r => r.id === c.rover || distance(c.end, r) >= encounterRange))
        const space = Math.max(...choices.map(c => distanceToPlace(c.end, gate)))
        preferChoice(c => distanceToPlace(c.end, gate) >= Math.min(clearance, space - 3))
      }
    } else if (due || goal === farmGate || performers.includes(next)) {
      if (preferChoice(entersGate)) {
        // Stop just inside the gate so the animal can clear the approach next turn.
        const entry = Math.min(...choices.map(c => distance(c.segments[0][0], c.end)))
        preferChoice(c => distance(c.segments[0][0], c.end) <= entry + 5)
      } else if (preferChoice(c => c.rover === next)) {
        preferChoice(c => distance(c.segments[0][0], c.end) >= 12)
        const nearest = Math.min(...choices.map(c => distance(c.end, gate)))
        preferChoice(c => distance(c.end, gate) <= nearest + 2)
      }
    } else {
      preferChoice(c => !entersGate(c))
    }
  }

  // The lead follows the human-selected place. Partners keep their own visits.
  if (goal !== undefined) {
    if (!preferChoice(arrives) && !preferChoice(c => c.visit?.relation === "pass") &&
        preferChoice(c => c.visit?.relation === "approach")) {
      const nearest = Math.min(...choices.map(c => distanceToPlace(c.end, destinations[0])))
      preferChoice(c => distanceToPlace(c.end, destinations[0]) <= nearest + 5)
    }
  }

  const leads = preferProgress(choices)
  choices = leads
  // Count partners too, so alternating solos and groups doesn't leave the
  // same animal taking every solo.
  if (farm) {
    const available = new Set(choices.map(c => c.rover))
    const fewest = Math.min(...Array.from(available, appearances))
    preferChoice(c => appearances(c.rover) === fewest)
  }

  // Apply each preference only if it leaves a safe option across the cast.
  function prefer(test: (steps: readonly string[]) => boolean) {
    return preferChoice(c => test(c.primitives.map(shape)))
  }
  const kinds = new Map(library.map(m => [shape(m.name), m.kind]))
  const recent = history.slice(-3).flatMap(beat => beat.actions.map(action => action.primitives.map(shape)))
  const lastAction = history.at(-1)?.actions[0]
  const last = lastAction?.primitives.map(shape) ?? []
  prefer(steps => !sameSequence(steps, last))
  // Keep short changes of place and spacing available even when the usual
  // preferences would force another long combination or a redundant spin.
  const alternatives = choices.filter(c => c.primitives.length <= 2 &&
    (distance(rovers.find(r => r.id === c.rover)!, c.end) >= 12 || c.visit?.relation === "face"))
  const arrivals = new Map<Visit["zone"], Candidate>()
  for (const choice of choices) {
    if (choice.visit?.relation !== "arrive") continue
    const previous = arrivals.get(choice.visit.zone)
    if (!previous || choice.primitives.length < previous.primitives.length) arrivals.set(choice.visit.zone, choice)
  }
  // Give a fresh drawing a turn even when it only fits as a solo movement.
  const used = recent.flat()
  const preferDrawing = (except: string[]) =>
    prefer(steps => steps.some(step => kinds.get(step) === "path" && !except.includes(step)))
  if (!preferDrawing(used)) preferDrawing(last)
  if (!preferChoice(travels)) preferChoice(c => !!c.visit || c.departure !== undefined)
  if (goal === undefined) {
    preferChoice(c => !!c.visit && c.visit.zone === destination(c.rover))
    preferChoice(c => !!c.visit && c.visit.zone !== lastAction?.visit?.zone)
  }
  // Don't tack on a turn away from a place we're still approaching.
  preferChoice(c => c.visit?.relation !== "approach" || kinds.get(shape(c.primitives.at(-1)!)) !== "turn"
    || destinations.some(z => z.id === c.visit?.zone && facesPlace(c.end, z)))
  const lastSteps = new Set(history.at(-1)?.actions.flatMap(a => a.primitives.map(shape)))
  prefer(steps => steps.every(step => !lastSteps.has(step)))
  prefer(steps => steps.length > 1)
  prefer(steps => steps.every((step, i) => kinds.get(step) !== "path" || steps.indexOf(step) === i))
  // Avoid stacking turns or straight runs when we can interleave different gestures.
  prefer(steps => steps.every((step, i) =>
    i === 0 || kinds.get(step) === "path" || kinds.get(step) !== kinds.get(steps[i - 1])))
  prefer(steps => !recent.some(previous => sameSequence(steps, previous)))
  preferChoice(arrives)
  prefer(steps => steps.every(step => kinds.get(step) !== "path" || !last.includes(step)))
  prefer(steps => steps[0] !== last.at(-1))
  // A longer sequence can still repeat the previous pair of steps.
  prefer(steps => steps.every((step, i) =>
    i === 0 || !last.some((prev, j) => prev === steps[i - 1] && last[j + 1] === step)))
  prefer(steps => steps.some(step => !used.includes(step)))
  if (recent.at(-2)?.length === last.length) prefer(steps => steps.length !== last.length)

  // Aim for half shared turns, catching up after a solo-only route or a
  // manual selection. The finale still invites the whole cast.
  const finale = history.length === storyTurns - 1
  const shared = history.filter(beat => beat.actions.length > 1).length
  const together = shared * 2 < history.length
  const count = performers.length || (finale ? actors.length : together ? Math.min(2 + shared % 2, actors.length) : 1)
  const partners = count === 1 ? [] : actors.map(rover => {
    const { id } = rover
    let options = preferProgress(all.filter(c => c.rover === id && !formations.has(c.primitives[0]) && (!gate || !entersGate(c))))
    // While the gate clears, let the next animal get ready. Other helpers
    // should neither crowd the exit nor drift out of reach of their turn.
    if (gate && next && !performers.length) {
      const nearest = Math.min(...options.map(c => distance(c.end, gate)))
      const ready = options.filter(c => {
        if (id === next) return distance(c.end, gate) <= nearest + 2
        if (arrived.some(r => r.id === id)) return distanceToPlace(c.end, gate) >= clearance
        return distance(c.end, gate) <= distance(rover, gate) && distanceToPlace(c.end, gate) >= 20
      })
      if (ready.length) options = ready
    }
    return { id, options: [...options.filter(c => c.primitives.length === 1), ...sample(options.filter(c => c.primitives.length > 1), 16)] }
  }).sort((a, b) => a.id === next ? -1 : b.id === next ? 1 : appearances(a.id) - appearances(b.id))
  function assemble(lead: Candidate, index: number) {
    const group = [plan(lead)]
    const formation = formations.get(lead.primitives[0])
    if (formation) return [...group, ...formation.filter(c => c.rover !== lead.rover).map(plan)]
    for (const { id, options } of partners) {
      if (group.length === count) break
      if (id === lead.rover || !options.length) continue
      const partner = join(group, options, index + group.length - 1)
      if (partner) group.push(partner)
    }
    return group
  }
  const menu = new Set([
    ...sample(choices, 12), ...arrivals.values(), ...sample(alternatives, 12), ...sample(groupMoves, 12),
  ])
  let groups = Array.from(menu, assemble)
  if (count > 1 && !groups.some(group => group.length === count)) {
    groups.push(...sample(leads, 24).map(assemble))
  }
  const size = groups.some(group => group.length === count) ? count
    : performers.length || Math.max(1, ...groups.map(group => group.length))
  groups = groups.filter(group => group.length === size)
  for (const group of groups) {
    const event = encounter(group, rovers, zones, focus, current)
    if (event) event.plan.action = { ...event.plan.action, proximity: event.proximity }
  }
  // Keep different social outcomes and destinations on the short menu.
  const distinct = new Map<string, Plan[]>()
  for (const group of groups) {
    const { rover, departure, visit } = group[0].action
    const actor = group.find(p => p.action.proximity)?.action
    const contact = actor?.proximity
    const key = [rover, departure, visit?.zone, visit?.relation, actor?.rover, contact?.other, contact?.relation, contact?.sharedPlace].join("/")
    if (!distinct.has(key)) distinct.set(key, group)
  }
  const limit = Math.max(4, Math.floor(12 / size))
  const options = sample([...distinct.values()], limit)
  // Different gestures can express different intentions at the same place.
  if (options.length < limit) options.push(...sample(groups.filter(g => !options.includes(g)), limit - options.length))
  groups = options
  // Keep every in-range observer on the short menu, even if a different pair
  // won the caption. The paths count as evidence only after the group arrives.
  for (const group of groups) {
    for (const plan of group) {
      const witnesses = rovers.filter(r => r.id !== plan.action.rover &&
        closestPass(plan.motion.path, group.find(p => p.action.rover === r.id)?.motion.path ?? [r]) <= encounterRange)
      plan.action = { ...plan.action, witnesses: witnesses.map(r => r.id) }
    }
  }
  // Act on the signal from the last completed turn using an offered safe route.
  const gateSignal = history.at(-1)?.gateSignal
  if (gate && gateSignal && history.length === signalTurn) {
    const signals = groups.filter(([{ action }]) => gateSignal === "Call back"
      ? action.witnesses?.length
      : action.primitives.some(name => kinds.get(shape(name)) === "turn"))
    if (signals.length) groups = signals
  }
  const previous = history.at(-1)?.actions
  const repeatsLast = previous?.length === size && groups.every(group => group.every(({ action }) =>
    previous.some(p => p.rover === action.rover && sameSequence(p.primitives.map(shape), action.primitives.map(shape)))))
  return { groups, repeatsLast }
}

export function perform(rovers: Rover[], group: Plan[]): Rover[] {
  if (rovers.some(r => r.status === "Moving")) return rovers
  return rovers.map(rover => {
    const motion = group.find(p => p.action.rover === rover.id)?.motion
    if (!motion) return rover
    const end = motion.path.at(-1)!
    return { ...rover, target: bounded(end.x, end.y), status: "Moving", motion }
  })
}

function step(rover: Rover, dots: number): Rover {
  if (rover.motion) {
    const { path, progress } = rover.motion
    const end = Math.min(path.length - 1, progress + dots)
    const moved = { ...rover, ...poseAt(path, end) }
    return end === path.length - 1 ? finish(moved, "Arrived") : { ...moved, motion: { ...rover.motion, progress: end } }
  }

  const { x, y, target } = rover
  const remaining = distance(rover, target)
  const fraction = remaining === 0 ? 1 : Math.min(1, dots / remaining)
  return {
    ...rover,
    x: x + (target.x - x) * fraction,
    y: y + (target.y - y) * fraction,
    heading: heading(rover, target),
    status: fraction === 1 ? "Arrived" : "Moving",
  }
}

export function advance(rovers: Rover[], seconds: number, speed: number) {
  const next = [...rovers]
  const together = rovers.filter(r => r.motion).length > 1
  // Advance every actor at most one dot at a time, even on a slow frame.
  for (let budget = speed * seconds; budget > 0; budget -= 1) {
    // Compare simultaneous performers at the same instant, including early arrivals.
    const frame = together ? next.map(r => r.motion ? step(r, Math.min(1, budget)) : r) : undefined
    for (const [index, rover] of next.entries()) {
      if (rover.status !== "Moving") continue
      const moved = frame?.[index] ?? step(rover, Math.min(1, budget))
      if (!inside(moved) || occupied(frame ?? next, rover.id, moved)) {
        next[index] = finish(rover, "Blocked")
        if (rover.motion) return stopAll(next)
      } else next[index] = moved
    }
  }
  return next
}
