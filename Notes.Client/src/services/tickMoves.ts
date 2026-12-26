import type { NumberLimits } from "@/utils/numberSetting.ts"

// How long a ticked entry stays before it moves, set per device in Settings, in seconds
export const moveTickedDelay: NumberLimits = { min: 0, max: 60, default: 2, step: 1 }

interface Waiting {
  // In the order they were ticked, in which they move
  entryIds: Set<string>
  timer: ReturnType<typeof setTimeout>
}

/**
 * The checklist entries that were just ticked or unticked and will move for it. They wait, so that an entry ticked by accident can be unticked before it goes
 * away. The entries of a note move together once none was toggled for that long: otherwise the list would shift under someone who ticks several.
 */
export class TickMoves {
  private readonly move: (noteId: string, entryIds: string[]) => void
  private readonly waiting = new Map<string, Waiting>()

  constructor(move: (noteId: string, entryIds: string[]) => void) {
    this.move = move
  }

  /**
   * An entry was ticked or unticked. One that is still waiting was toggled back, so it stays where it is.
   */
  toggled(noteId: string, entryId: string, delay: number) {
    const waiting = this.waiting.get(noteId)
    clearTimeout(waiting?.timer)
    const entryIds = waiting?.entryIds ?? new Set<string>()
    if (!entryIds.delete(entryId)) {
      entryIds.add(entryId)
    }

    if (entryIds.size === 0) {
      this.waiting.delete(noteId)
      return
    }

    this.waiting.set(noteId, { entryIds, timer: setTimeout(() => this.finish(noteId), delay) })
    // Adding it again changes nothing
    document.addEventListener("visibilitychange", this.onHidden)
  }

  /**
   * Forgets the waiting entries: the user's data is being closed.
   */
  clear() {
    for (const { timer } of this.waiting.values()) {
      clearTimeout(timer)
    }

    this.waiting.clear()
  }

  // A page out of view can be closed without another word, so nothing waits there
  private readonly onHidden = () => {
    if (document.visibilityState === "hidden") {
      for (const noteId of this.waiting.keys()) {
        this.finish(noteId)
      }
    }
  }

  private finish(noteId: string) {
    const waiting = this.waiting.get(noteId)
    if (waiting) {
      clearTimeout(waiting.timer)
      this.waiting.delete(noteId)
      this.move(noteId, [...waiting.entryIds])
    }
  }
}
