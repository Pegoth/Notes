import { computed, shallowRef } from "vue"
import { rebaseEdit, rebaseSelection } from "@/utils/textRebase.ts"

export interface TextSelection {
  start: number
  end: number
}

/**
 * What a change has to do with the caret and the steps.
 */
export interface TextChangeInfo {
  // The selection before and after it
  from: TextSelection
  to: TextSelection
  // For changes that belong together when they follow each other, such as typing: what is typed and where
  group?: string
}

interface Step {
  before: string
  after: string
  // The selection before and after the change
  from: TextSelection
  to: TextSelection
  // Changes of one kind that follow each other quickly are one step
  group?: string
  at: number
}

// Typing goes into the step before when the pause was shorter (ms), and starts a new one with the next word when the step got long
const PAUSE = 1000
const LONG = 30
// The least of the two limits counts: a step holds two whole texts
const MAX_STEPS = 200
const MAX_CHARACTERS = 10_000_000

/**
 * Undo and redo for a text that is shown in several fields, or as a table: the browser's own knows only one field.
 * Changes from other devices aren't steps. Taking a step back keeps them, as it is made as an edit in the text of now.
 */
export function createTextHistory() {
  const undos = shallowRef<readonly Step[]>([])
  const redos = shallowRef<readonly Step[]>([])

  /**
   * Remembers a change.
   * @param group What was done and where, for changes that belong together when they follow each other, such as typing; undefined for a step of its own.
   */
  function record(before: string, after: string, from: TextSelection, to: TextSelection, group?: string, now = Date.now()) {
    if (before === after) {
      return
    }

    redos.value = []
    const last = undos.value.at(-1)
    if (last && group !== undefined && last.group === group && last.after === before && now - last.at < PAUSE && !isNewWord(last, after, to)) {
      undos.value = undos.value.with(-1, { ...last, after, to, at: now })
      return
    }

    const steps = [...undos.value, { before, after, from, to, group, at: now }].slice(-MAX_STEPS)
    let size = steps.reduce((sum, step) => sum + step.before.length + step.after.length, 0)
    while (steps.length > 1 && size > MAX_CHARACTERS) {
      const { before: old, after: next } = steps.shift()!
      size -= old.length + next.length
    }

    undos.value = steps
  }

  function isNewWord(last: Step, after: string, { start }: TextSelection) {
    return Math.abs(last.after.length - last.before.length) >= LONG && start > 1 && /^\s\S$/.test(after.slice(start - 2, start))
  }

  function take(from: typeof undos, into: typeof redos, current: string, turn: (step: Step) => { before: string, after: string, selection: TextSelection }) {
    const step = from.value.at(-1)
    if (!step) {
      return undefined
    }

    const { before, after, selection } = turn(step)
    const text = rebaseEdit(before, after, current)
    from.value = from.value.slice(0, -1)
    into.value = [...into.value, { ...step, group: undefined }]
    return { text, selection: text === after ? selection : rebaseSelection(after, text, selection.start, selection.end) }
  }

  /**
   * Takes the last step back.
   * @param current The text as it is now.
   * @returns The text without the step, with the selection from before it; undefined when there is none.
   */
  const undo = (current: string) => take(undos, redos, current, ({ before, after, from }) => ({ before: after, after: before, selection: from }))

  /**
   * Makes the last step that was taken back again.
   */
  const redo = (current: string) => take(redos, undos, current, ({ before, after, to }) => ({ before, after, selection: to }))

  function clear() {
    undos.value = []
    redos.value = []
  }

  return { record, undo, redo, clear, canUndo: computed(() => undos.value.length > 0), canRedo: computed(() => redos.value.length > 0) }
}

export type TextHistory = ReturnType<typeof createTextHistory>

/**
 * What a key does to the history: Ctrl+Z, Ctrl+Y and Ctrl+Shift+Z, with the Command key on Apple devices.
 */
export function historyKey(event: KeyboardEvent): "undo" | "redo" | undefined {
  if (!(event.ctrlKey || event.metaKey) || event.altKey) {
    return undefined
  }

  const key = event.key.toLowerCase()
  if (key === "z") {
    return event.shiftKey ? "redo" : "undo"
  }

  return key === "y" && !event.shiftKey ? "redo" : undefined
}
