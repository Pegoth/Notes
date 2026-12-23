/* eslint-disable unicorn/no-this-outside-of-class */
import type { MeResponse, NoticeData } from "@/models/api.ts"
import { defineStore } from "pinia"

// The cached identity, so the app can open the right local data while offline
export const useSessionStore = defineStore("session", {
  state: () => ({
    userId: undefined as number | undefined,
    userName: undefined as string | undefined,
    isAdmin: false,
    // Admin actions don't ask for the password until then (ISO date)
    freshUntil: undefined as string | undefined,
    // Notices answered here that the server may still send: a device newer than a notice can't close it for the others
    hiddenNotices: [] as Pick<NoticeData, "id" | "at">[],
    // The same for those marked as read here
    readNotices: [] as Pick<NoticeData, "id" | "at">[]
  }),
  getters: {
    isLoggedIn(): boolean {
      return this.userId !== undefined
    }
  },
  actions: {
    set(me: MeResponse) {
      this.userId = me.userId
      this.userName = me.userName
      this.isAdmin = me.isAdmin
      this.freshUntil = me.freshUntil ?? undefined
    },
    hideNotice({ id, at }: NoticeData) {
      this.hiddenNotices.push({ id, at })
    },
    markNoticesRead(notices: NoticeData[]) {
      this.readNotices.push(...notices.map(({ id, at }) => ({ id, at })))
    },
    clear() {
      this.$reset()
    }
  },
  persist: true
})
