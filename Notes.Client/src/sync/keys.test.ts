import { describe, expect, it } from "vitest"
import cases from "./keys.cases.json"
import { compareByKey, compareOrdinal, isValidKey, keyBetween, keyForDrop, repairTies } from "./keys.ts"

function note(id: string, sortKey: string) {
  return { id, sortKey }
}

// Applies the repaired keys and returns the ids in display order
function apply(items: { id: string, sortKey: string }[], changes: Map<string, string>) {
  return items.map(item => ({ ...item, sortKey: changes.get(item.id) ?? item.sortKey })).toSorted(compareByKey)
}

describe("compareOrdinal", () => {
  it("compares by code unit, not by locale", () => {
    expect(compareOrdinal("B", "a")).toBe(-1)
    expect(compareOrdinal("a", "B")).toBe(1)
    expect(compareOrdinal("Z9", "a0")).toBe(-1)
    expect(compareOrdinal("a0", "a0")).toBe(0)
  })

  it("breaks key ties by id", () => {
    expect([note("b", "a0"), note("a", "a0"), note("c", "Zz")].toSorted(compareByKey).map(n => n.id)).toEqual(["c", "a", "b"])
  })
})

describe("isValidKey", () => {
  it.each([
    ["a0", true],
    ["a1V", true],
    ["Zz", true],
    ["", false],
    ["a", false], // the integer part is too short
    ["a10", false], // trailing zero
    ["0", false], // not a head character
    ["a-", false],
    ["a".padEnd(257, "1"), false]
  ])("%s is %s", (key, expected) => {
    expect(isValidKey(key)).toBe(expected)
  })
})

describe("keyBetween", () => {
  it("creates a first key", () => {
    expect(isValidKey(keyBetween(null, null))).toBe(true)
  })

  it.each([
    [null, "a0"],
    ["a0", null],
    ["a0", "a1"],
    ["a0", "a0V"],
    ["Zz", "a0"]
  ])("sorts between %s and %s", (prev, next) => {
    const key = keyBetween(prev, next)
    expect(isValidKey(key)).toBe(true)
    if (prev) {
      expect(key > prev).toBe(true)
    }
    if (next) {
      expect(key < next).toBe(true)
    }
  })

  it("skips a tie to the next distinct key", () => {
    const key = keyBetween("a0", "a0", ["a0", "a1"])
    expect(key > "a0" && key < "a1").toBe(true)
  })

  it("skips an invalid or out-of-order next key", () => {
    const key = keyBetween("a0", "a10", ["Zz", "a2"])
    expect(key > "a0" && key < "a2").toBe(true)
  })

  it("goes to the end when nothing usable follows", () => {
    expect(keyBetween("a5", "a5") > "a5").toBe(true)
  })

  it("treats an invalid previous key as the start", () => {
    expect(keyBetween("0", "a0") < "a0").toBe(true)
  })

  it("never throws on bad input", () => {
    expect(() => keyBetween("", "")).not.toThrow()
    expect(() => keyBetween("!!", "??", ["", "a"])).not.toThrow()
  })
})

describe("repairTies", () => {
  it("changes nothing when the keys are distinct and valid", () => {
    expect(repairTies([note("1", "a0"), note("2", "a1"), note("3", "Zz")]).size).toBe(0)
  })

  it("keeps the smallest id in each tie and re-keys the rest in id order", () => {
    const items = [note("c", "a1"), note("a", "a1"), note("b", "a1"), note("d", "a2"), note("e", "a0")]
    const changes = repairTies(items)

    expect([...changes.keys()].toSorted()).toEqual(["b", "c"])
    const repaired = apply(items, changes)
    expect(repaired.map(n => n.id)).toEqual(["e", "a", "b", "c", "d"])
    expect(new Set(repaired.map(n => n.sortKey)).size).toBe(items.length)
  })

  it("replaces invalid keys without changing the order", () => {
    const items = [note("1", "a0"), note("2", "a10"), note("3", "a2"), note("4", "0")]
    const changes = repairTies(items)

    expect([...changes.keys()].toSorted()).toEqual(["2", "4"])
    const repaired = apply(items, changes)
    expect(repaired.map(n => n.id)).toEqual(["4", "1", "2", "3"])
    expect(repaired.every(n => isValidKey(n.sortKey))).toBe(true)
  })

  it("re-keys a tie at the end of the list", () => {
    const items = [note("1", "a0"), note("2", "a5"), note("3", "a5")]
    const repaired = apply(items, repairTies(items))
    expect(repaired.map(n => n.id)).toEqual(["1", "2", "3"])
    expect(repaired[2]!.sortKey > "a5").toBe(true)
  })

  it("makes the same changes on every device, so they converge", () => {
    const items = [note("x", "a0"), note("y", "a0"), note("z", "a0"), note("w", "a1"), note("v", "a1")]
    const first = repairTies(items)
    const second = repairTies(items.toReversed())

    expect([...second.entries()].toSorted()).toEqual([...first.entries()].toSorted())
    expect(repairTies(apply(items, first)).size).toBe(0)
  })
})

describe("keyForDrop", () => {
  // Moves the note at `from` to `to` and returns the list in its new order
  function move<T>(list: T[], from: number, to: number): T[] {
    const result = [...list]
    result.splice(to, 0, ...result.splice(from, 1))
    return result
  }

  const all = [note("a", "a0"), note("b", "a1"), note("c", "a2"), note("d", "a3"), note("e", "a4")]

  it("places the note between its neighbours in the full list", () => {
    const displayed = move(all, 0, 2) // b c a d e
    const key = keyForDrop(displayed, all, 2)!
    expect(key > "a2" && key < "a3").toBe(true)
  })

  it("moves to the start and the end", () => {
    expect(keyForDrop(move(all, 3, 0), all, 0)! < "a0").toBe(true)
    expect(keyForDrop(move(all, 1, 4), all, 4)! > "a4").toBe(true)
  })

  it("lands right after the previous note of a filtered view, without tying with notes outside it", () => {
    // The group shows a, c and e; e moves between a and c, where b sits outside the group
    const displayed = [all[0]!, all[4]!, all[2]!]
    const key = keyForDrop(displayed, all, 1)!
    expect(key > "a0" && key < "a1").toBe(true)
  })

  it("lands right before the next note when it becomes the first of a filtered view", () => {
    // The group shows b and d; d moves before b, where a sits outside the group
    const displayed = [all[3]!, all[1]!]
    const key = keyForDrop(displayed, all, 0)!
    expect(key > "a0" && key < "a1").toBe(true)
  })

  it("skips a note that ties with the previous one", () => {
    // b and c tie; d moves after b
    const tied = [note("a", "a0"), note("b", "a1"), note("c", "a1"), note("d", "a2")]
    const displayed = [tied[0]!, tied[1]!, tied[3]!, tied[2]!]
    expect(keyForDrop(displayed, tied, 2)! > "a1").toBe(true)
  })

  it("needs no key when the note is alone", () => {
    expect(keyForDrop([all[0]!], all, 0)).toBeUndefined()
  })
})

// Shared with the server's SortKeys, which places what AI apps add and move
describe("keys.cases.json", () => {
  it("checks keys", () => {
    for (const { key, valid } of cases.valid) {
      expect(isValidKey(key), key).toBe(valid)
    }
  })

  it("makes keys between neighbours", () => {
    for (const { previous, following, key } of cases.between) {
      expect(keyBetween(previous, following[0], following.slice(1)), `${previous} and ${following}`).toBe(key)
    }
  })

  it("makes keys beside a neighbour", () => {
    for (const { others, neighbour, after, key } of cases.beside) {
      const all = others.map((sortKey, i) => note(String(i).padStart(3, "0"), sortKey))
      const moved = note("moved", "a0")
      const displayed = after ? [all[neighbour]!, moved] : [moved, all[neighbour]!]
      expect(keyForDrop(displayed, [...all, moved], after ? 1 : 0), `${others} at ${neighbour}`).toBe(key)
    }
  })
})
