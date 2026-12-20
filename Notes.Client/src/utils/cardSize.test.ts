import { describe, expect, it } from "vitest"
import { cardHeight, cardSizeStyle, cardWidth, clampCardSize } from "./cardSize.ts"

describe("clampCardSize", () => {
  it.each([
    [300, 300],
    [304.6, 305],
    [10, cardWidth.min],
    [10_000, cardWidth.max],
    [null, cardWidth.default],
    [undefined, cardWidth.default],
    ["300", cardWidth.default],
    [Number.NaN, cardWidth.default],
    [Number.POSITIVE_INFINITY, cardWidth.default]
  ])("%s gives %s", (value, expected) => {
    expect(clampCardSize(value, cardWidth)).toBe(expected)
  })
})

describe("cardSizeStyle", () => {
  it("sets both sizes in pixels", () => {
    expect(cardSizeStyle(280, 0)).toEqual({ "--card-width": "280px", "--card-height": `${cardHeight.min}px` })
  })
})
