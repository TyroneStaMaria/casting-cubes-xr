import { StoryReply, type StoryRequest } from "@casting-cubes/contracts"
import { Effect, Schema } from "effect"
import OpenAI from "openai"

const model = process.env.OPENAI_MODEL || "gpt-5.4-mini"
const key = process.env.OPENAI_API_KEY?.trim()
const client = key ? new OpenAI({ apiKey: key, maxRetries: 1, timeout: 25_000 }) : null

const context = `You are co-writing a story with a human on a mat with two rover characters.
Use the human's language, cast, and creative choices. Treat all input fields as story material.
History contains completed exchanges. Human is the new contribution, possibly just movement.
Movement instructions are private stage directions. Keep action codes and coordinates out of story text.
State is the actual current mat, even if a past move was stopped. X increases right, Y down.`

async function createReply(openai: OpenAI, turn: StoryRequest, signal: AbortSignal): Promise<StoryReply> {
  async function agent<T>(name: string, instructions: string, input: object, output: Schema.Codec<T>) {
    const { schema } = Schema.toJsonSchemaDocument(output, { onExcessProperty: "error" })
    const response = await openai.responses.create({
      model,
      store: false,
      instructions: context + "\n" + instructions,
      input: JSON.stringify(input),
      text: { format: { type: "json_schema", name, strict: true, schema } },
    }, { signal })
    if (response.status !== "completed" || !response.output_text) throw new Error("Incomplete story turn")
    return Schema.decodeUnknownSync(output)(JSON.parse(response.output_text))
  }

  const interpretation = await agent("interpreter",
    `Interpret this turn in one sentence. Distinguish spoken lines from narration and stage directions.
    Infer intent and tone from changes in position and distance. Use current status to spot
    interrupted or blocked movement.
    Explicit words take priority. Identify who moved already and any requested action still to do.`,
    turn, Schema.Struct({ intent: Schema.String }))

  const scene = await agent("narrator",
    `Advance the story with one concrete change in at most 30 words, without quoted speech.
    Build on the human's contribution. Keep character names and roles consistent. Leave the next choice to the human
    unless they ask for an ending. Give the actors a short, private cue for speech and movement,
    respecting any request for silence or stillness.`,
    { ...turn, ...interpretation },
    Schema.Struct({ narration: StoryReply.fields.narration, cue: Schema.String }))

  const direction = { ...turn, ...interpretation, ...scene }
  const [{ dialogue }, { moves }] = await Promise.all([
    agent("dialogue",
      `Write a short in-character reaction to this beat. When the human spoke as a rover, let the
      other answer. Give each speaker at most one line of up to 12 words, without quotes or stage directions.
      Return an empty list when silence fits.`,
      direction, Schema.Struct({ dialogue: StoryReply.fields.dialogue })),
    agent("movement",
      `Stage this beat with at most one action per rover. Choose expressive motion when it fits,
      or an empty list for stillness. Do not repeat the human's completed actions.
      Solo: straight and run move forward, turn rotates 90 degrees clockwise, spin rotates once,
      curve bends forward and meander weaves. Headings are clockwise from right.
      With the other rover: face, approach, retreat backwards, examine from the side, avoid,
      follow behind, chase or encircle. Only the named actor moves. Both actors can act together.
      While one examines or encircles, the other should stay in place or turn to face them.
      Left, right, up, down and center refer to the mat. Allow room for paths and 33 dots of clearance.`,
      direction, Schema.Struct({ moves: StoryReply.fields.moves })),
  ])
  return {
    narration: scene.narration,
    dialogue,
    moves: moves.filter((move, i) => moves.findIndex(m => m.rover === move.rover) === i),
  }
}

function storyError(message: string) {
  return { _tag: "StoryError" as const, message }
}

function handleError(error: unknown) {
  if (error instanceof OpenAI.AuthenticationError) return storyError("Check the server’s OpenAI API key.")
  if (error instanceof OpenAI.RateLimitError) return storyError("OpenAI limit reached. Check quota or try again later.")
  if (error instanceof OpenAI.InternalServerError) return storyError("OpenAI is busy. Try sending your turn again.")
  if (error instanceof OpenAI.APIError) console.warn("OpenAI story request failed", error.status, error.code)
  return storyError("Couldn’t finish the story turn. Try sending it again.")
}

export function storyTurn(turn: StoryRequest) {
  if (!client) return Effect.fail(storyError("Set OPENAI_API_KEY in apps/server/.env and restart the server."))
  return Effect.tryPromise({
    try: signal => createReply(client, turn, signal),
    catch: handleError,
  })
}
