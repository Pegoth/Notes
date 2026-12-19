import type { ConnectionAction, ConnectionPermissionsData, GroupAccess } from "@/models/api.ts"

// How much a connected AI app may do, as one choice. "custom" is any other combination of actions.
export type AccessLevel = "read" | "edit" | "full" | "custom"

export const ACCESS_LEVELS: readonly AccessLevel[] = ["read", "edit", "full", "custom"]

export const CONNECTION_ACTIONS: readonly ConnectionAction[] = [
  "CreateNotes",
  "EditNotes",
  "TickEntries",
  "OrganizeNotes",
  "DeleteNotes",
  "ViewHistory",
  "RestoreVersions",
  "ManageGroups",
  "DeleteGroups"
]

export const GROUP_ACCESSES: readonly GroupAccess[] = ["None", "Read", "Full"]

const LEVEL_ACTIONS: Record<Exclude<AccessLevel, "custom">, readonly ConnectionAction[]> = {
  read: [],
  edit: ["CreateNotes", "EditNotes", "TickEntries", "OrganizeNotes"],
  full: CONNECTION_ACTIONS
}

// The action that comes with another one, as on the server (ConnectorAccess.Can)
const INCLUDED_IN: Partial<Record<ConnectionAction, ConnectionAction>> = {
  TickEntries: "EditNotes",
  ViewHistory: "RestoreVersions"
}

/**
 * What a new connection starts from: reading and editing, in every group. Deleting always has to be chosen.
 */
export function defaultPermissions(): ConnectionPermissionsData {
  return {
    actions: [...LEVEL_ACTIONS.edit],
    otherGroups: "Full",
    ungrouped: "Full",
    groups: []
  }
}

// #region Actions
/**
 * Whether the action comes with another allowed one, so it can't be turned off by itself.
 */
export function isIncluded(actions: readonly ConnectionAction[], action: ConnectionAction) {
  const by = INCLUDED_IN[action]
  return by !== undefined && actions.includes(by)
}

export function isAllowed(actions: readonly ConnectionAction[], action: ConnectionAction) {
  return actions.includes(action) || isIncluded(actions, action)
}

/**
 * Allows or forbids one action and leaves every other as it is.
 */
export function setAction(actions: readonly ConnectionAction[], action: ConnectionAction, allowed: boolean): ConnectionAction[] {
  return CONNECTION_ACTIONS.filter(a => a === action ? allowed : actions.includes(a))
}

/**
 * The level with exactly these actions.
 */
export function levelOf(actions: readonly ConnectionAction[]): AccessLevel {
  return (["read", "edit", "full"] as const).find(level => CONNECTION_ACTIONS.every(a => isAllowed(actions, a) === LEVEL_ACTIONS[level].includes(a))) ?? "custom"
}

/**
 * The actions after picking a level. Custom keeps the current ones and adds the history, which only Full has otherwise.
 */
export function actionsOf(level: AccessLevel, current: readonly ConnectionAction[]): ConnectionAction[] {
  return level === "custom"
    ? CONNECTION_ACTIONS.filter(a => current.includes(a) || a === "ViewHistory" || a === "RestoreVersions")
    : [...LEVEL_ACTIONS[level]]
}
// #endregion

// #region Groups
/**
 * The access to a group: its own, or that of the other groups while it has none.
 */
export function groupAccessOf(permissions: ConnectionPermissionsData, groupId: string): GroupAccess {
  return permissions.groups.find(g => g.groupId === groupId)?.access ?? permissions.otherGroups
}

export function setGroupAccess(permissions: ConnectionPermissionsData, groupId: string, access: GroupAccess): ConnectionPermissionsData {
  return {
    ...permissions,
    groups: [...permissions.groups.filter(g => g.groupId !== groupId), { groupId, access }]
  }
}

/**
 * Whether some notes are off limits or read only, whatever the actions are.
 */
export function hasGroupLimits(permissions: ConnectionPermissionsData) {
  return permissions.otherGroups !== "Full" || permissions.ungrouped !== "Full" || permissions.groups.some(g => g.access !== "Full")
}
// #endregion
