import type { ConnectionAction } from "@/models/api.ts"
import { describe, expect, it } from "vitest"
import {
  ACCESS_LEVELS,
  actionsOf,
  CONNECTION_ACTIONS,
  defaultPermissions,
  groupAccessOf,
  hasGroupLimits,
  isAllowed,
  isIncluded,
  levelOf,
  setAction,
  setGroupAccess
} from "./connectionPermissions.ts"

const history: ConnectionAction[] = ["ViewHistory", "RestoreVersions"]

describe("levels", () => {
  it("starts with reading and editing, without deleting or the history", () => {
    const { actions } = defaultPermissions()

    expect(levelOf(actions)).toBe("edit")
    for (const action of ["DeleteNotes", "DeleteGroups", "ManageGroups", ...history] as ConnectionAction[]) {
      expect(isAllowed(actions, action), action).toBe(false)
    }
  })

  it("recognizes the level of its own actions", () => {
    for (const level of ACCESS_LEVELS.filter(l => l !== "custom")) {
      expect(levelOf(actionsOf(level, []))).toBe(level)
      // Whatever was chosen before
      expect(actionsOf(level, CONNECTION_ACTIONS)).toEqual(actionsOf(level, []))
    }
  })

  it("has the history in Full and in a picked Custom only", () => {
    expect(history.some(a => actionsOf("read", []).includes(a))).toBe(false)
    expect(history.some(a => actionsOf("edit", []).includes(a))).toBe(false)
    expect(history.every(a => actionsOf("full", []).includes(a))).toBe(true)
    expect(history.every(a => actionsOf("custom", []).includes(a))).toBe(true)
  })

  it("keeps the other switches when Custom is picked", () => {
    expect(actionsOf("custom", ["DeleteNotes"])).toEqual(["DeleteNotes", ...history])
    expect(actionsOf("custom", actionsOf("edit", []))).toEqual([...actionsOf("edit", []), ...history])
  })

  it("takes included actions as chosen", () => {
    // Stored without the ticking that editing brings
    expect(levelOf(["CreateNotes", "EditNotes", "OrganizeNotes"])).toBe("edit")
    expect(levelOf(["EditNotes"])).toBe("custom")
  })
})

describe("actions", () => {
  it("changes only the one switch", () => {
    for (const action of CONNECTION_ACTIONS) {
      expect(setAction([], action, true)).toEqual([action])
      expect(setAction(CONNECTION_ACTIONS, action, false)).toEqual(CONNECTION_ACTIONS.filter(a => a !== action))
    }
  })

  it("shows what comes with another action", () => {
    expect(isIncluded(["EditNotes"], "TickEntries")).toBe(true)
    expect(isAllowed(["EditNotes"], "TickEntries")).toBe(true)
    expect(isIncluded(["RestoreVersions"], "ViewHistory")).toBe(true)
    expect(isIncluded(["TickEntries"], "EditNotes")).toBe(false)
    expect(isAllowed(["ViewHistory"], "RestoreVersions")).toBe(false)

    // It goes again with the action that brought it
    expect(isAllowed(setAction(["EditNotes"], "EditNotes", false), "TickEntries")).toBe(false)
  })
})

describe("groups", () => {
  it("follow the other groups until they are set", () => {
    let permissions = { ...defaultPermissions(), otherGroups: "None" as const }
    expect(groupAccessOf(permissions, "a")).toBe("None")

    permissions = setGroupAccess(permissions, "a", "Full") as typeof permissions
    permissions = setGroupAccess(permissions, "a", "Read") as typeof permissions
    expect(permissions.groups).toEqual([{ groupId: "a", access: "Read" }])
    expect(groupAccessOf(permissions, "a")).toBe("Read")
    expect(groupAccessOf(permissions, "b")).toBe("None")
  })

  it("count as limited when any of them is", () => {
    const permissions = defaultPermissions()

    expect(hasGroupLimits(permissions)).toBe(false)
    expect(hasGroupLimits(setGroupAccess(permissions, "a", "Full"))).toBe(false)
    expect(hasGroupLimits(setGroupAccess(permissions, "a", "Read"))).toBe(true)
    expect(hasGroupLimits({ ...permissions, ungrouped: "None" })).toBe(true)
    expect(hasGroupLimits({ ...permissions, otherGroups: "Read" })).toBe(true)
  })
})
