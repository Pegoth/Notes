import type { NoticeData, NoticeKind } from "@/models/api.ts"

// What a notification offers beside reading and dismissing it. The bell knows what each does, and has its text
export type NoticeAction = "itWasMe" | "logOut" | "showPasskeys"

export interface NoticeView {
  icon: string
  color: string
  // The main one last
  actions: NoticeAction[]
}

const views: Record<NoticeKind, NoticeView> = {
  NewLogin: { icon: "mdi-shield-alert-outline", color: "warning", actions: ["itWasMe", "logOut"] },
  PasskeyAdded: { icon: "mdi-fingerprint", color: "warning", actions: ["showPasskeys"] },
  DeviceErased: { icon: "mdi-cellphone-remove", color: "success", actions: [] }
}

export function getNoticeView(kind: NoticeKind): NoticeView {
  return views[kind]
}

/**
 * Whether both are the same news: a notice comes back with a new time when its device logs in again.
 */
export function isSameNotice(a: Pick<NoticeData, "id" | "at">, b: Pick<NoticeData, "id" | "at">) {
  return a.id === b.id && a.at === b.at
}
