import { computed, inject, type InjectionKey, provide, type Ref } from "vue"

// The filter's search terms, for the components that draw a note's text
const highlightKey: InjectionKey<Readonly<Ref<readonly string[]>>> = Symbol("highlight")

// Outside the notes grids (the editor's preview, for one) nothing is highlighted
const noTerms = computed<readonly string[]>(() => [])

/**
 * Highlights the terms (from `parseQuery`) in the text of the notes below this component.
 */
export function provideHighlight(terms: Readonly<Ref<readonly string[]>>) {
  provide(highlightKey, terms)
}

/**
 * The terms to highlight here; empty when none.
 */
export function useHighlight(): Readonly<Ref<readonly string[]>> {
  return inject(highlightKey, noTerms)
}
