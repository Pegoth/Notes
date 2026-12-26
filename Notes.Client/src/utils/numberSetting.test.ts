import { describe, expect, it } from "vitest"
import { clampNumber } from "./numberSetting.ts"

const limits = { min: 200, max: 600, default: 260, step: 10 }

describe("clampNumber", () => {
  it.each([
    [300, 300],
    [304.6, 305],
    [10, limits.min],
    [10_000, limits.max],
    [null, limits.default],
    [undefined, limits.default],
    ["300", limits.default],
    [Number.NaN, limits.default],
    [Number.POSITIVE_INFINITY, limits.default]
  ])("%s gives %s", (value, expected) => {
    expect(clampNumber(value, limits)).toBe(expected)
  })
})
