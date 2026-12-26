import { describe, expect, it } from "vitest"
import { cardHeight, cardSizeStyle } from "./cardSize.ts"

describe("cardSizeStyle", () => {
  it("sets both sizes in pixels", () => {
    expect(cardSizeStyle(280, 0)).toEqual({ "--card-width": "280px", "--card-height": `${cardHeight.min}px` })
  })
})
