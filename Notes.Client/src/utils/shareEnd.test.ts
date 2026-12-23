import { describe, expect, it } from "vitest"
import { getExpiresAt, isValidShareEnd, MAX_SHARE_END_AMOUNT, newShareEnd, type ShareEnd } from "./shareEnd.ts"

const now = Date.parse("2026-12-23T10:00:00Z")

function custom(amount: number, unit: ShareEnd["unit"] = "hours"): ShareEnd {
  return { choice: "custom", amount, unit }
}

describe("getExpiresAt", () => {
  it.each<[string, ShareEnd, string | null]>([
    ["never", newShareEnd(), null],
    ["a day", { ...newShareEnd(), choice: "1" }, "2026-12-24T10:00:00.000Z"],
    ["a week", { ...newShareEnd(), choice: "7" }, "2026-12-30T10:00:00.000Z"],
    ["30 days", { ...newShareEnd(), choice: "30" }, "2027-01-22T10:00:00.000Z"],
    ["5 hours", custom(5), "2026-12-23T15:00:00.000Z"],
    ["90 days", custom(90, "days"), "2027-03-23T10:00:00.000Z"]
  ])("%s", (_, end, expected) => {
    expect(getExpiresAt(end, "2026-12-25T00:00:00Z", now)).toBe(expected)
  })

  it("keeps the end that is set until another one is chosen", () => {
    const set = "2026-12-25T00:00:00Z"
    expect(newShareEnd(set).choice).toBe("keep")
    expect(newShareEnd(null).choice).toBe("never")
    expect(getExpiresAt(newShareEnd(set), set, now)).toBe(set)
  })
})

describe("isValidShareEnd", () => {
  it("wants a whole number for the custom choice only", () => {
    expect([1, MAX_SHARE_END_AMOUNT].map(amount => isValidShareEnd(custom(amount)))).toEqual([true, true])
    expect([0, -1, 1.5, Number.NaN, MAX_SHARE_END_AMOUNT + 1].map(amount => isValidShareEnd(custom(amount)))).toEqual([false, false, false, false, false])
    expect(isValidShareEnd({ choice: "never", amount: 0, unit: "days" })).toBe(true)
    // The longest one is still a date
    expect(getExpiresAt(custom(MAX_SHARE_END_AMOUNT, "days"), null, now)).toMatch(/^2054-/)
  })
})
