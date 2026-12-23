import { describe, expect, it } from "vitest"
import { getLoginRedirect, getLoginRoute } from "@/utils/loginRedirect.ts"

describe("getLoginRoute", () => {
  it.each(["/", "/groups/1?note=2", "/share#secret", "/share?app=missing#secret"])("leads back to %s", fullPath => {
    const route = getLoginRoute(fullPath)

    // The query is sent to the server, the hash isn't
    expect(route.query.redirect).not.toContain("secret")
    expect(getLoginRedirect(route.query.redirect, route.hash)).toBe(fullPath)
  })
})

describe("getLoginRedirect", () => {
  it.each([undefined, null, "", "https://elsewhere.example", "//elsewhere.example", ["/a"]])("stays in the app for %j", redirect => {
    expect(getLoginRedirect(redirect, "#secret")).toBe("/")
  })
})
