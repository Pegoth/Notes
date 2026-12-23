import { describe, expect, it } from "vitest"
import { getLinkToken, getShareLinkAddress } from "@/utils/shareLink.ts"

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

describe("getLinkToken", () => {
  it.each(["", "#", token, `#${token.slice(1)}`, `#${token}a`, `#${token.slice(1)}/`, `#${token.slice(1)}%`, `#${token}\n`])("refuses %j", hash => {
    expect(getLinkToken(hash)).toBeUndefined()
  })
})
