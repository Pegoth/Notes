import type { FormatRun } from "@/utils/textFormat.ts"
import { type ComputedRef, inject, type InjectionKey, provide } from "vue"

/**
 * What the tick boxes in a FormattedText do, wherever they are in it: also in the cells of a table and in a slider's label.
 */
export interface TickBoxScope {
  tickable: ComputedRef<boolean>
  // `place` is where the box's "[" is in the text, or in the label of `slider`
  tick: (place: number, slider?: FormatRun) => void
}

const tickBoxesKey: InjectionKey<TickBoxScope> = Symbol("tickBoxes")

export function provideTickBoxes(scope: TickBoxScope) {
  provide(tickBoxesKey, scope)
}

export function useTickBoxes(): TickBoxScope | undefined {
  return inject(tickBoxesKey, undefined)
}
