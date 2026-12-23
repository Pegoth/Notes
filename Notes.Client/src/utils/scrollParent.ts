/**
 * The nearest element around the given one that scrolls vertically.
 */
export function scrollParent(element: Element | null | undefined): HTMLElement | undefined {
  for (let current = element?.parentElement; current; current = current.parentElement) {
    const { overflowY } = getComputedStyle(current)
    if (overflowY === "auto" || overflowY === "scroll") {
      return current
    }
  }

  return undefined
}
