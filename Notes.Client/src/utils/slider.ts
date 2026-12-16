import type { SliderDefinition } from "@/utils/textFormat.ts"
import { cleanNumber } from "@/utils/calc.ts"

/**
 * The value within the slider's range.
 */
export function clampSlider(slider: SliderDefinition, value: number): number {
  return Math.min(Math.max(value, slider.min), slider.max)
}

/**
 * The next mark of the slider's grid (min + k × step) above or below the value, within its range. The max counts as a mark even when the grid misses it.
 */
export function stepSlider(slider: SliderDefinition, value: number, direction: 1 | -1): number {
  const index = cleanNumber((clampSlider(slider, value) - slider.min) / slider.step)
  const next = direction === 1 ? Math.floor(index) + 1 : Math.ceil(index) - 1
  return clampSlider(slider, cleanNumber(slider.min + next * slider.step))
}

/**
 * The decimals the slider's numbers have at most: the value field takes no more.
 */
export function sliderDecimals(slider: SliderDefinition): number {
  return Math.max(...[slider.min, slider.value, slider.max, slider.step].map(number => decimals(number)))
}

function decimals(value: number): number {
  for (let digits = 0; digits < 10; digits++) {
    if (Number.isInteger(cleanNumber(value * 10 ** digits))) {
      return digits
    }
  }

  return 10
}

/**
 * The values of a note's variables: the one set on this device within the slider's range, or the default.
 */
export function sliderValues(sliders: ReadonlyMap<string, SliderDefinition>, stored: Readonly<Record<string, number>> | undefined): Map<string, number> {
  const values = new Map<string, number>()
  for (const [name, slider] of sliders) {
    const value = stored?.[name]
    values.set(name, value === undefined ? slider.value : clampSlider(slider, value))
  }

  return values
}
