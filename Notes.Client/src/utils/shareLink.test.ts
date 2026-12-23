import { describe, expect, it } from "vitest"
import { getAppLinkAddress, getLinkToken, getShareLinkAddress } from "@/utils/shareLink.ts"

const token = "AbCdEfGhIjKlMnOpQrStUvWxYz0123456789-_AbCdE"

describe("getShareLinkAddress", () => {
  it.each([
    [false, `https://notes.example/share#${token}`],
    [true, `https://notes.example/public#${token}`]
  ])("puts the token after a # (public: %s)", (isPublic, expected) => {
    expect(getShareLinkAddress({ isPublic, token }, "https://notes.example")).toBe(expected)
    expect(getLinkToken(new URL(expected).hash)).toBe(token)
  })
})

describe("getAppLinkAddress", () => {
  it("names the app, the link and the page to come back to", () => {
    const [target, intent] = getAppLinkAddress(token, "https://notes.example:8443").split("#Intent;")
    expect(target).toBe("intent://open")
    // Nothing of an address may end a part of the intent early
    expect(intent!.split(";").map(part => decodeURIComponent(part))).toEqual([
      "scheme=link.pegoth.notes",
      "package=link.pegoth.notes",
      `S.link=https://notes.example:8443/share#${token}`,
      `S.browser_fallback_url=https://notes.example:8443/share?app=missing#${token}`,
      "end"
    ])
  })
})

describe("getLinkToken", () => {
  it.each(["", "#", token, `#${token.slice(1)}`, `#${token}a`, `#${token.slice(1)}/`, `#${token.slice(1)}%`, `#${token}\n`])("refuses %j", hash => {
    expect(getLinkToken(hash)).toBeUndefined()
  })
})
