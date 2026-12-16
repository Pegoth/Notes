import type { CalcVariables } from "@/utils/calc.ts"
import { computed, type ComputedRef, inject, type InjectionKey, type MaybeRefOrGetter, provide, ref, toValue } from "vue"
import { useSlidersStore } from "@/stores/sliders.ts"
import { clampSlider, sliderValues } from "@/utils/slider.ts"
import { findSliders, type SliderDefinition } from "@/utils/textFormat.ts"

/**
 * A note's sliders and the values of its variables, shared by everything that draws the note's text.
 */
export interface SliderScope {
  // The sliders by name: the first one of a name defines it
  sliders: ComputedRef<ReadonlyMap<string, SliderDefinition>>
  values: ComputedRef<CalcVariables>
  // Sets a variable's value, within its slider's range
  set: (name: string, value: number) => void
}

const slidersKey: InjectionKey<SliderScope> = Symbol("sliders")

function createScope(noteId: MaybeRefOrGetter<string | undefined>, texts: MaybeRefOrGetter<Iterable<string>>): SliderScope {
  const store = useSlidersStore()
  // Without a note the values live as long as the scope
  const local = ref<Record<string, number>>({})

  const sliders = computed(() => findSliders(toValue(texts)))
  const values = computed(() => {
    const id = toValue(noteId)
    return sliderValues(sliders.value, id ? store.values[id] : local.value)
  })

  function set(name: string, value: number) {
    const slider = sliders.value.get(name)
    if (!slider) {
      return
    }

    // A slider at its default value keeps nothing, so a changed default applies to it
    const clamped = clampSlider(slider, value)
    const kept = clamped === slider.value ? undefined : clamped
    const id = toValue(noteId)
    if (id) {
      store.set(id, name, kept)
    } else if (kept === undefined) {
      delete local.value[name]
    } else {
      local.value[name] = kept
    }
  }

  return { sliders, values, set }
}

/**
 * Makes the note's sliders and their values known to the FormattedTexts inside this component. With a note id the values are kept on the device for the note;
 * without one (a new note not saved yet) only while the component lives.
 * @param texts Every text of the note: its text, or every checklist entry's.
 */
export function provideSliders(noteId: MaybeRefOrGetter<string | undefined>, texts: MaybeRefOrGetter<Iterable<string>>) {
  provide(slidersKey, createScope(noteId, texts))
}

/**
 * The sliders of the note around this component; outside a note, those of the given text, with values kept only while it lives.
 * Such a scope is provided too, so a slider's label inside the text calculates with the text's sliders.
 */
export function useSliders(text: MaybeRefOrGetter<string>): SliderScope {
  const injected = inject(slidersKey, null)
  if (injected) {
    return injected
  }

  const scope = createScope(undefined, () => [toValue(text)])
  provide(slidersKey, scope)
  return scope
}
