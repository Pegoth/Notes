import { describe, expect, it } from "vitest"
import { isConfirmed, noticeViews } from "@/utils/notices.ts"

describe("isConfirmed", () => {
  it("asks first for every button that can't easily be undone", () => {
    const unasked = new Set(Object.values(noticeViews).flatMap(view => view.actions).filter(action => !isConfirmed(action)))

    // The first only closes the notification (the device or the app stays in its list in Settings), the second opens a page
    expect([...unasked]).toEqual(["itWasMe", "showPasskeys"])
  })
})
