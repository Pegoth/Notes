import type { ShallowRef } from "vue"
import { nextTick, onScopeDispose, ref } from "vue"
import { type DropPosition, type FlatEntry, projectDrop } from "@/utils/checklistTree.ts"

// The horizontal distance of one depth level, in pixels
export const INDENT_WIDTH = 24
// The pointer must move this far before a drag starts, so a click on the handle does nothing
const startDistance = 4
// How long a finger must hold an entry before startOnHold drags it (ms), as long as for the notes (NotesGrid)
const holdDelay = 200
// A finger that moves further than this during the hold is scrolling
const holdTolerance = 8
// Auto-scroll starts this close to the scroller's edge
const scrollEdge = 48
// Auto-scroll speed at the very edge, in pixels per frame
const maxScrollSpeed = 16

export interface TreeDragOptions {
  // Holds the rows (elements with data-entry-id, in display order); the indicator's position is relative to it
  container: Readonly<ShallowRef<HTMLElement | null>>
  // The rows shown, the dragged one included; during a drag its descendants must be left out
  rows: () => readonly FlatEntry[]
  // The horizontal distance of one depth level in the rows; INDENT_WIDTH by default
  indentWidth?: number
  // The depth of the dragged subtree; 1 for an entry without children
  subtreeDepth: (id: string) => number
  drop: (id: string, position: DropPosition) => void
}

export interface DropIndicator {
  // Relative to the container
  top: number
  depth: number
}

interface DragState {
  id: string
  pointerId: number
  startX: number
  startY: number
  startDepth: number
  x: number
  y: number
  started: boolean
  // Runs during the hold that startOnHold waits for
  holdTimer?: ReturnType<typeof setTimeout>
  position?: DropPosition
  scroller?: HTMLElement
  frame?: number
}

function scrollParent(element: HTMLElement | null): HTMLElement | undefined {
  for (let current = element?.parentElement; current; current = current.parentElement) {
    const { overflowY } = getComputedStyle(current)
    if (overflowY === "auto" || overflowY === "scroll") {
      return current
    }
  }

  return undefined
}

/**
 * Drags tree entries with pointer events. The target row comes from the pointer's height and the depth from its horizontal offset.
 * The rows don't move during a drag; `indicator` shows where the entry would go. Esc cancels, and the list scrolls near its edges.
 */
export function useTreeDrag(options: TreeDragOptions) {
  // The entry being dragged, once the pointer has moved far enough
  const draggedId = ref<string>()
  const indicator = ref<DropIndicator>()
  let state: DragState | undefined
  const indentWidth = options.indentWidth ?? INDENT_WIDTH

  /**
   * Starts following the pointer; call it on the handle's pointerdown.
   */
  function start(event: PointerEvent, id: string, depth: number) {
    if (state || event.button !== 0 || !event.isPrimary) {
      return
    }

    // Keeps the focus where it is and stops text selection
    event.preventDefault()
    follow(event, id, depth)
  }

  /**
   * Like `start`, for rows that are dragged by any part of them: a finger drags after a short hold, so swipes still scroll the list. A mouse drags at once.
   * Needs `onTouchMove` on the container, and no text selection or context menu on the rows, whose long press would cancel the drag.
   */
  function startOnHold(event: PointerEvent, id: string, depth: number) {
    if (event.pointerType === "mouse") {
      start(event, id, depth)
      return
    }

    if (state || !event.isPrimary) {
      return
    }

    const held = follow(event, id, depth)
    held.holdTimer = setTimeout(() => {
      held.holdTimer = undefined
      begin(held)
    }, holdDelay)
  }

  /**
   * Keeps the page from scrolling under a finger that drags. It must be bound before the touch starts, or the browser doesn't wait for it.
   */
  function onTouchMove(event: TouchEvent) {
    if (state?.started && event.cancelable) {
      event.preventDefault()
    }
  }

  function follow(event: PointerEvent, id: string, depth: number) {
    state = { id, pointerId: event.pointerId, startX: event.clientX, startY: event.clientY, startDepth: depth, x: event.clientX, y: event.clientY, started: false }
    window.addEventListener("pointermove", onMove)
    window.addEventListener("pointerup", onUp)
    window.addEventListener("pointercancel", onCancel)
    // In the capture phase, so the dialog doesn't close on the Esc that cancels
    window.addEventListener("keydown", onKeydown, true)
    return state
  }

  function onMove(event: PointerEvent) {
    if (!state || event.pointerId !== state.pointerId) {
      return
    }

    state.x = event.clientX
    state.y = event.clientY
    if (!state.started) {
      const distance = Math.hypot(state.x - state.startX, state.y - state.startY)
      if (state.holdTimer !== undefined) {
        if (distance > holdTolerance) {
          end()
        }
        return
      }

      if (distance < startDistance) {
        return
      }

      begin(state)
    }

    project()
  }

  function begin(current: DragState) {
    current.started = true
    current.scroller = scrollParent(options.container.value)
    current.frame = requestAnimationFrame(autoScroll)
    draggedId.value = current.id
    document.body.classList.add("tree-dragging")
    // The dragged entry's descendants disappear at the next render
    void nextTick(project)
  }

  // Finds the gap under the pointer and the depth, and moves the indicator there
  function project() {
    const current = state
    const container = options.container.value
    if (!current?.started || !container) {
      return
    }

    const rows = options.rows().filter(row => row.item.id !== current.id)
    const elements = [...container.querySelectorAll<HTMLElement>("[data-entry-id]")].filter(element => element.dataset.entryId !== current.id)
    if (elements.length !== rows.length) {
      // Not rendered yet
      return
    }

    // The first row whose middle is below the pointer
    let gap = 0
    let high = elements.length
    while (gap < high) {
      const middle = Math.floor((gap + high) / 2)
      const rect = elements[middle]!.getBoundingClientRect()
      if (rect.top + rect.height / 2 < current.y) {
        gap = middle + 1
      } else {
        high = middle
      }
    }

    const depth = current.startDepth + Math.round((current.x - current.startX) / indentWidth)
    const projection = projectDrop(rows, gap, depth, options.subtreeDepth(current.id))
    current.position = projection
    if (!projection) {
      indicator.value = undefined
      return
    }

    const previous = elements[gap - 1]
    const top = previous ? previous.getBoundingClientRect().bottom : (elements[0]?.getBoundingClientRect().top ?? container.getBoundingClientRect().top)
    indicator.value = { top: top - container.getBoundingClientRect().top, depth: projection.depth }
  }

  function autoScroll() {
    const current = state
    if (!current?.started) {
      return
    }

    const scroller = current.scroller
    if (scroller) {
      const rect = scroller.getBoundingClientRect()
      let speed = 0
      if (current.y < rect.top + scrollEdge) {
        speed = -Math.min(1, (rect.top + scrollEdge - current.y) / scrollEdge)
      } else if (current.y > rect.bottom - scrollEdge) {
        speed = Math.min(1, (current.y - rect.bottom + scrollEdge) / scrollEdge)
      }

      if (speed !== 0) {
        const before = scroller.scrollTop
        scroller.scrollTop += Math.sign(speed) * Math.max(1, Math.round(Math.abs(speed) * maxScrollSpeed))
        if (scroller.scrollTop !== before) {
          project()
        }
      }
    }

    current.frame = requestAnimationFrame(autoScroll)
  }

  function onUp(event: PointerEvent) {
    if (!state || event.pointerId !== state.pointerId) {
      return
    }

    const { id, started, position } = state
    end()
    if (started) {
      suppressClick()
    }

    if (started && position) {
      options.drop(id, position)
    }
  }

  // The click that may follow a drag's release would tick the entry under the pointer
  function suppressClick() {
    function onClick(event: MouseEvent) {
      event.preventDefault()
      event.stopPropagation()
    }

    window.addEventListener("click", onClick, { capture: true, once: true })
    setTimeout(() => window.removeEventListener("click", onClick, true), 100)
  }

  function onCancel(event: PointerEvent) {
    if (state && event.pointerId === state.pointerId) {
      end()
    }
  }

  function onKeydown(event: KeyboardEvent) {
    if (event.key === "Escape") {
      event.preventDefault()
      event.stopPropagation()
      end()
    }
  }

  function end() {
    if (!state) {
      return
    }

    clearTimeout(state.holdTimer)
    if (state.frame !== undefined) {
      cancelAnimationFrame(state.frame)
    }

    window.removeEventListener("pointermove", onMove)
    window.removeEventListener("pointerup", onUp)
    window.removeEventListener("pointercancel", onCancel)
    window.removeEventListener("keydown", onKeydown, true)
    document.body.classList.remove("tree-dragging")
    state = undefined
    draggedId.value = undefined
    indicator.value = undefined
  }

  onScopeDispose(end)

  return { draggedId, indicator, start, startOnHold, onTouchMove, cancel: end }
}
