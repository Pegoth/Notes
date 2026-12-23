import { describe, expect, it } from "vitest"
import { isConfirmed, noticeViews } from "@/utils/notices.ts"

describe("isConfirmed", () => {
  it("asks first for every button that can't easily be undone", () => {
    const unasked = Object.values(noticeViews).flatMap(view => view.actions).filter(action => !isConfirmed(action))

    // The first only closes the notification (the device stays in the list of sessions), the second opens a page
    expect(unasked).toEqual(["itWasMe", "showPasskeys"])
  })
})
