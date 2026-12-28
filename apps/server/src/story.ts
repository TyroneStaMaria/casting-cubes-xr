import { farmAnimals, farmLandmarks, LandmarkName, type StoryRequest, type Visit } from "@casting-cubes/contracts"
import { Effect, Schema } from "effect"
import OpenAI from "openai"

const model = process.env.OPENAI_MODEL || "gpt-5.4-mini"
const key = process.env.OPENAI_API_KEY?.trim()
const client = key ? new OpenAI({ apiKey: key, maxRetries: 1, timeout: 25_000 }) : null

const instructions = `Treat the opening, history and movement names as story data.
Choose one offered action and copy its action field exactly. Keep each rover in its role.
Give the gesture meaning. A retreat can betray a bluff. A sudden turn can mean someone
recognized a voice. The audience sees the movements. Never list steps, read out movement
labels, explain your intent or mention robots. Use the taught names as clues to intent.
Vary actors and gestures where they fit.

Only the chosen character moves. Respect the order and direction of any motion you mention.
Each step starts at the previous step's end pose. The end pose is a prediction.
Positive dots move forward, negative dots backward. Positive turns rotate clockwise in place.
A path contains [forward, right, elapsed milliseconds] relative to the heading at that step.
Mat X increases right, Y down. Headings increase clockwise from right.
Only origin and visit describe actual locations. Never invent a starting point or destination.
Without a visit, leave the character's location implicit. Map labels alone imply no travel.
Keep rover IDs, coordinates, stage directions and analysis out of the narration.`

const mapStyle = `Name four distinct landmarks for this opening in the story's language.
Use places from the text first, then fill any empty spots with plausible nearby features.
Choose fixed destinations the characters can visit. Exclude people and portable props.
Use short map labels, one or two words each without an article.
Set visitedPlace to the next stop for the chosen action, not a place the character has
already left. Put the three remaining names in otherPlaces. If there is no visit,
choose a main setting for visitedPlace. The human controls where the markers go.`

const storyStyle = `Tell the next moment of the human's story aloud. Write ONLY the new passage
in narration, about 15 to 35 words in one to three complete sentences. Match the opening's
language, voice, characters and setting. Pick up a specific detail from the last event.
Show what matters to the character through dialogue, a telling detail or a choice.
Focus on one expressive gesture at most. Let the audience see the rest on the mat.
Let the next character react to what just happened. Stay with one problem until it
has a payoff, then build on that consequence. Vary the rhythm. No recap or explanation.`

const visitStyle = `Weave the chosen visit into the passage. Split it once at the place name.
The simulator inserts that name between beforePlace and afterPlace. Leave all landmark
names out of both parts. Either part can include whole sentences or dialogue. End
beforePlace with the preposition and article for the actual visit, in the story's
language. In English, use "to the" for arrive, "toward the" for approach, "past the"
for pass, "by the" for stay, "from the" for leave and "facing the" for face.
Only arrive and stay end inside. An approach stops outside. Pass crosses and exits.`

const storyCues = [
  "Let a character try for something they care about. Show why it isn't easy.",
  "Let the last choice have a surprising consequence. Use it to find a new way to tackle the same problem.",
  "Show how an earlier detail helps solve the immediate problem. Let us feel what changes as a result.",
]

const rhymeStyle = `Choose the offered verse whose gesture best acts out this moment in
the song. Vary the dance steps, rhythms and places. The simulator sings the chosen verse.`

const gait = { Cow: "ambled", Duck: "waddled", Pig: "trotted", Sheep: "skipped", Horse: "pranced", Hen: "strutted" }
const farmLead = { arrive: "At", approach: "Nearing", pass: "Past", stay: "By", leave: "Leaving", face: "Facing" }
const direction = { arrive: "to", approach: "toward", pass: "past", stay: "by", leave: "from", face: "to face" }

function farmVerse(request: StoryRequest, choice: StoryRequest["choices"][number], index: number) {
  const { name, sound } = farmAnimals[choice.rover - 1]
  const { visit } = choice
  const lead = visit ? `${farmLead[visit.relation]} the ${farmLandmarks[visit.zone].toLowerCase()}, ` : ""
  // The lyric lands on the final gesture. The caption shows the full sequence.
  const gesture = request.library.find(m => m.name === choice.primitives.at(-1))!
  let verb = gait[name]
  if (gesture.kind === "path") verb = "danced"
  else if (gesture.kind === "turn") verb = Math.abs(gesture.degrees) >= 180 ? "spun round" : "turned"
  else if (gesture.dots < 0) verb = "stepped back"
  const dancer = `${lead}${name} ${verb}`
  const verses = [
    `${dancer}. What was that?\nA squeak inside the farmer’s hat!`,
    `“Come dance!” ${dancer} to show the way.\n“I’m shy,” squeaked Mouse. “Maybe someday.”`,
    `${dancer} and softly said,\n“Then dance inside the hat instead!”`,
    `Two tiny feet poked out below.\n${dancer}. “Go, little feet, go!”`,
    `${dancer}. The hat did too!\n“I’m learning how to dance like you!”`,
    `Up flew the hat! ${dancer} to see\nMouse dancing proudly. “Look at me!”`,
    `${dancer}. The crowd fell still.\nMouse felt a shiver, then a thrill!`,
    `${dancer} and called out, “Please,\nteach us how you shake those knees!”`,
    `“Like this!” ${dancer} and took a bow.\nShy little Mouse was the teacher now!`,
  ]
  return `${verses[index % verses.length]}\n${sound}, ${sound.toLowerCase()}! E-I-E-I-O!`
}

function describeVisit(before: string, place: string, after: string, visit: Visit) {
  // Keep English movement wording tied to the measured outcome. Other languages
  // supply their own phrasing on either side of the landmark.
  const lead = before.trim().replace(/\b(to|towards?|into|past|from|by|at|near)(?= the$|$)/i, direction[visit.relation])
  const name = /\bthe$/i.test(lead) ? place.replace(/^the /i, "") : place
  return [lead, name, after.trim()].join(" ").replace(/ +([,.;!?])/g, "$1")
}

async function direct(openai: OpenAI, request: StoryRequest, signal: AbortSignal) {
  const library = request.library.map(movement => movement.kind === "path"
    ? { ...movement, samples: movement.samples.map(p => [p.x, p.y, p.ms]) }
    : movement)
  const landmarks = request.farm ? farmLandmarks : request.landmarks
  const beatIndex = request.beatNumber === undefined ? request.history.length : request.beatNumber - 1
  const choices = request.choices.map(({ rover, primitives, end, visit, origin }, i) => ({
    action: `${i + 1}. ${request.farm ? farmAnimals[rover - 1].name : `Rover ${rover}`} · ${primitives.join(" → ")}`,
    rover, end, origin: origin === undefined ? undefined : landmarks?.[origin],
    visit: visit && { place: landmarks?.[visit.zone] ?? "visitedPlace", relation: visit.relation },
    verse: request.farm ? farmVerse(request, request.choices[i], beatIndex) : undefined,
  }))
  const action = Schema.Literals(choices.map(c => c.action))
  const hasVisit = choices.every(c => c.visit)
  const phrase = Schema.String.check(Schema.isPattern(/\S/), Schema.isMaxLength(hasVisit ? 230 : 460))
  const narration = hasVisit ? Schema.Struct({ beforePlace: phrase, afterPlace: phrase }) : phrase
  const decision = request.farm ? Schema.Struct({ action }) : landmarks
    ? Schema.Struct({ action, narration })
    : Schema.Struct({
      action, visitedPlace: LandmarkName,
      otherPlaces: Schema.Array(LandmarkName).check(Schema.isBetweenLength(3, 3)), narration,
    })
  const { schema } = Schema.toJsonSchemaDocument(decision, { onExcessProperty: "error" })
  const response = await openai.responses.create({
    model,
    store: false,
    instructions: [request.farm ? rhymeStyle : storyStyle, instructions, !landmarks && mapStyle,
      !request.farm && hasVisit && visitStyle, !request.farm && storyCues[beatIndex % storyCues.length],
    ].filter(Boolean).join("\n\n"),
    input: JSON.stringify({ state: request.state, library, choices, story: request.story, history: request.history }),
    text: { format: { type: "json_schema", name: "story_beat", strict: true, schema } },
  }, { signal })
  if (response.status !== "completed" || !response.output_text) throw new Error("Incomplete story beat")

  const result: {
    action: string
    narration?: string | { beforePlace: string; afterPlace: string }
    visitedPlace?: string
    otherPlaces?: readonly string[]
  } = Schema.decodeUnknownSync(decision)(JSON.parse(response.output_text))
  const index = choices.findIndex(c => c.action === result.action)
  const { rover, primitives, visit } = request.choices[index]
  if (!result.narration) return { narration: choices[index].verse!, rover, primitives, visit }

  const map = result.otherPlaces && [...result.otherPlaces]
  if (map && result.visitedPlace) map.splice(visit?.zone ?? 0, 0, result.visitedPlace)
  const text = typeof result.narration === "string" ? result.narration.trim()
    : describeVisit(result.narration.beforePlace, (landmarks ?? map)![visit!.zone], result.narration.afterPlace, visit!)
  return { narration: text, rover, primitives, visit, landmarks: map }
}

function storyError(message: string) {
  return { _tag: "StoryError" as const, message }
}

function handleError(error: unknown) {
  if (error instanceof OpenAI.AuthenticationError) return storyError("Check the server’s OpenAI API key.")
  if (error instanceof OpenAI.RateLimitError) return storyError("OpenAI limit reached. Check quota or try again later.")
  if (error instanceof OpenAI.APIError) console.warn("OpenAI story request failed", error.status, error.code)
  return storyError("Couldn’t continue the story. Try again or preview a movement.")
}

export function nextBeat(request: StoryRequest) {
  if (!client) return Effect.fail(storyError("Set OPENAI_API_KEY in apps/server/.env and restart the server."))
  return Effect.tryPromise({
    try: signal => direct(client, request, signal),
    catch: handleError,
  })
}
