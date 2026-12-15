import type { StoryInput, StoryReply, StoryRequest } from "@casting-cubes/contracts"
import { Effect, Result } from "effect"
import { useEffect, useState, type Dispatch, type SetStateAction } from "react"
import { client } from "./client"
import { actOut, humanMoves, snapshot, type Rover } from "./simulation"

export function useStory(rovers: Rover[], setRovers: Dispatch<SetStateAction<Rover[]>>) {
  const [history, setHistory] = useState<StoryRequest["history"]>([])
  const [speaker, setSpeaker] = useState<StoryInput["speaker"]>("Narrator")
  const [text, setText] = useState("")
  const [before, setBefore] = useState<Rover[]>([])
  const [pending, setPending] = useState<AbortController | null>(null)
  const [error, setError] = useState("")
  const [speech, setSpeech] = useState<StoryReply["dialogue"]>([])
  const human = { speaker, text: text.trim(), moves: humanMoves(before, rovers) }
  const canSend = !!(human.text || human.moves.length) && !pending && !rovers.some(r => r.status === "Moving")

  useEffect(() => {
    if (!speech.length) return
    const timer = window.setTimeout(() => setSpeech(speech.slice(1)), 5000)
    return () => clearTimeout(timer)
  }, [speech])

  function cancel() {
    pending?.abort()
    setSpeech([])
  }

  function recordMove(id: number) {
    cancel()
    if (!before.some(r => r.id === id)) setBefore([...before, rovers.find(r => r.id === id)!])
  }

  function resetStage() {
    cancel()
    setBefore([])
  }

  function newStory() {
    resetStage()
    setHistory([])
    setSpeaker("Narrator")
    setText("")
    setError("")
  }

  async function submit() {
    if (!canSend) return
    const controller = new AbortController()
    const { signal } = controller
    setPending(controller)
    setError("")
    setSpeech(human.text && speaker !== "Narrator"
      ? [{ rover: speaker === "Rover 1" ? 1 : 2, text: human.text }] : [])

    // Keep the opening cast and premise alongside the most recent exchanges.
    const context = history.length <= 10 ? history : [history[0], ...history.slice(-9)]
    const payload = { history: context, human, state: snapshot(rovers) }
    try {
      const result = await Effect.runPromise(client.story.turn({ payload }).pipe(Effect.result), { signal })
      if (signal.aborted) return
      if (Result.isFailure(result)) {
        setError(result.failure._tag === "StoryError" ? result.failure.message : "Can’t reach the story server. Try again.")
        return
      }
      const reply = result.success
      setHistory([...history, { human, reply }])
      setSpeech(reply.dialogue)
      setRovers(current => actOut(current, reply.moves))
      setBefore([])
      setText("")
    } catch {
      if (!signal.aborted) setError("Can’t reach the story server. Try again.")
    } finally {
      setPending(null)
    }
  }

  return {
    history, human, text, setText, setSpeaker, pending, error, speech: speech[0],
    canSend, submit, cancel, recordMove, resetStage, newStory,
  }
}
