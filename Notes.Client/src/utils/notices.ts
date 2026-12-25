import type { NoticeData, NoticeKind } from "@/models/api.ts"

// What a notification offers beside reading and dismissing it. The bell knows what each does, and has its text
export type NoticeAction = "itWasMe" | "logOut" | "disconnect" | "showPasskeys" | "ignore" | "decline" | "accept" | "delete" | "adopt"

// These can't easily be undone, or do more than the button says: they ask first, and say what will happen
export type ConfirmedAction = "logOut" | "disconnect" | "ignore" | "decline" | "accept" | "delete" | "adopt"

export const confirmations: Record<ConfirmedAction, { icon: string, color: string }> = {
  logOut: { icon: "mdi-logout", color: "error" },
  disconnect: { icon: "mdi-link-off", color: "error" },
  ignore: { icon: "mdi-account-cancel-outline", color: "error" },
  decline: { icon: "mdi-close", color: "error" },
  accept: { icon: "mdi-check", color: "primary" },
  delete: { icon: "mdi-delete", color: "error" },
  adopt: { icon: "mdi-note-check-outline", color: "primary" }
}

export interface NoticeView {
  icon: string
  color: string
  // The main one last
  actions: NoticeAction[]
}

export const noticeViews: Record<NoticeKind, NoticeView> = {
  NewLogin: { icon: "mdi-shield-alert-outline", color: "warning", actions: ["itWasMe", "logOut"] },
  PasskeyAdded: { icon: "mdi-fingerprint", color: "warning", actions: ["showPasskeys"] },
  ConnectionAdded: { icon: "mdi-connection", color: "warning", actions: ["itWasMe", "disconnect"] },
  DeviceErased: { icon: "mdi-cellphone-remove", color: "success", actions: [] },
  ShareInvited: { icon: "mdi-account-arrow-left-outline", color: "secondary", actions: ["ignore", "decline", "accept"] },
  ShareAccepted: { icon: "mdi-account-check-outline", color: "success", actions: [] },
  ShareDeclined: { icon: "mdi-account-remove-outline", color: "warning", actions: [] },
  ShareLeft: { icon: "mdi-account-off-outline", color: "warning", actions: [] },
  ShareEnded: { icon: "mdi-account-off-outline", color: "warning", actions: ["delete", "adopt"] },
  LinkOpened: { icon: "mdi-link-variant", color: "secondary", actions: [] }
}

export function getNoticeView(kind: NoticeKind): NoticeView {
  return noticeViews[kind]
}

export function isConfirmed(action: NoticeAction): action is ConfirmedAction {
  return action in confirmations
}

/**
 * Whether both are the same news: a notice comes back with a new time when its device logs in again.
 */
export function isSameNotice(a: Pick<NoticeData, "id" | "at">, b: Pick<NoticeData, "id" | "at">) {
  return a.id === b.id && a.at === b.at
}
