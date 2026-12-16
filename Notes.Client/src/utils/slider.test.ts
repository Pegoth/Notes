import type { SliderDefinition } from "./textFormat.ts"
import { describe, expect, it } from "vitest"
import { clampSlider, sliderDecimals, sliderValues, stepSlider } from "./slider.ts"
import { findSliders, hasSlider, isSliderOnly } from "./textFormat.ts"

const quarter: SliderDefinition = { name: "x", min: 1, value: 5, max: 10, step: 0.25 }
const ragged: SliderDefinition = { name: "y", min: 0, value: 0, max: 10, step: 3 }

describe("stepSlider", () => {
  it("goes to the next mark", () => {
    expect(stepSlider(quarter, 5, 1)).toBe(5.25)
    expect(stepSlider(quarter, 5, -1)).toBe(4.75)
    expect(stepSlider({ ...quarter, step: 0.1 }, 2.6, 1)).toBe(2.7)
  })

  it("goes from a value between marks to the nearest one that way", () => {
    expect(stepSlider(quarter, 5.1, 1)).toBe(5.25)
    expect(stepSlider(quarter, 5.1, -1)).toBe(5)
  })

  it("stays within the range, and counts the max as a mark", () => {
    expect(stepSlider(quarter, 10, 1)).toBe(10)
    expect(stepSlider(quarter, 1, -1)).toBe(1)
    expect(stepSlider(ragged, 9, 1)).toBe(10)
    expect(stepSlider(ragged, 10, -1)).toBe(9)
  })
})

describe("sliderDecimals", () => {
  it("is the most decimals of the slider's numbers", () => {
    expect(sliderDecimals(quarter)).toBe(2)
    expect(sliderDecimals(ragged)).toBe(0)
    expect(sliderDecimals({ name: "z", min: -0.5, value: 0, max: 1, step: 0.001 })).toBe(3)
  })
})

describe("sliderValues", () => {
  it("takes the stored values within the range, and the defaults", () => {
    const sliders = new Map([["x", quarter], ["y", ragged]])
    expect(sliderValues(sliders, undefined)).toEqual(new Map([["x", 5], ["y", 0]]))
    expect(sliderValues(sliders, { x: 7.5, y: 20, gone: 1 })).toEqual(new Map([["x", 7.5], ["y", 10]]))
    expect(clampSlider(quarter, -3)).toBe(1)
  })
})

describe("findSliders", () => {
  it("takes the first slider of each name, from every text", () => {
    const sliders = findSliders(["${slider:x/1/5/10}", "a ${slider:X/0/1/2}\n${slider:y/0/1/2}", "${code}${slider:z/0/1/2}${/code}"])
    expect([...sliders.keys()]).toEqual(["x", "y"])
    expect(sliders.get("x")?.max).toBe(10)
  })
})

describe("hasSlider and isSliderOnly", () => {
  it("find sliders that aren't text", () => {
    expect(hasSlider("a\n${slider:x/1/2/3}")).toBe(true)
    expect(hasSlider("${slider:x/3/2/1}")).toBe(false)
    expect(isSliderOnly("${slider:x/1/2/3}label${/slider}")).toBe(true)
    expect(isSliderOnly("${slider:x/1/2/3}\n")).toBe(false)
    expect(isSliderOnly("a${slider:x/1/2/3}")).toBe(false)
  })
})
