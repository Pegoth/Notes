import { describe, expect, it } from "vitest"
import { getAuthorizeUrl, getConnectProblem, getRedirectHost, isLoopback } from "./connectRequest.ts"

function request(changes: Record<string, string | undefined> = {}) {
  const params = new URLSearchParams()
  for (const [key, value] of Object.entries({
    client_id: "claude",
    redirect_uri: "https://claude.ai/api/mcp/auth_callback",
    code_challenge: "abc",
    ...changes
  })) {
    if (value !== undefined) {
      params.set(key, value)
    }
  }

  return params
}

describe("getConnectProblem", () => {
  it("accepts a whole request", () => {
    expect(getConnectProblem(request())).toBeUndefined()
    expect(getConnectProblem(request({ expired: "true" }))).toBeUndefined()
  })

  it("refuses an incomplete one", () => {
    for (const parameter of ["client_id", "redirect_uri", "code_challenge"]) {
      expect(getConnectProblem(request({ [parameter]: undefined })), parameter).toBe("request")
    }

    expect(getConnectProblem(request({ redirect_uri: "claude" }))).toBe("request")
    expect(getConnectProblem(new URLSearchParams())).toBe("request")
  })

  it("knows the server's errors only", () => {
    expect(getConnectProblem(request({ error: "client" }))).toBe("client")
    expect(getConnectProblem(request({ error: "request" }))).toBe("request")
    expect(getConnectProblem(request({ error: "Call this number" }))).toBe("request")
  })
})

describe("getRedirectHost", () => {
  it("shows the real host", () => {
    expect(getRedirectHost(request())).toBe("claude.ai")
    expect(getRedirectHost(request({ redirect_uri: "https://claude.ai@evil.example/callback" }))).toBe("evil.example")
    expect(getRedirectHost(request({ redirect_uri: "http://localhost:8080/callback" }))).toBe("localhost:8080")
    expect(getRedirectHost(request({ redirect_uri: "my-app:/callback" }))).toBe("my-app:")
  })

  it("recognizes this device", () => {
    for (const host of ["localhost", "localhost:8080", "127.0.0.1:33418", "[::1]:80"]) {
      expect(isLoopback(host), host).toBe(true)
    }

    for (const host of ["claude.ai", "localhost.example.com", "127.0.0.1.example.com", "my-app:", ""]) {
      expect(isLoopback(host), host).toBe(false)
    }
  })
})

describe("getAuthorizeUrl", () => {
  it("keeps the app's request and adds the answer", () => {
    const params = request({ state: "a b&c=d", expired: "true", ticket: "old" })
    const url = new URL(getAuthorizeUrl(params, { ticket: "new" }), "https://notes.example.com")

    expect(url.pathname).toBe("/api/OAuth/Authorize")
    expect(Object.fromEntries(url.searchParams)).toEqual({
      client_id: "claude",
      redirect_uri: "https://claude.ai/api/mcp/auth_callback",
      code_challenge: "abc",
      state: "a b&c=d",
      ticket: "new"
    })

    const denied = new URL(getAuthorizeUrl(params, { denied: "true" }), "https://notes.example.com").searchParams
    expect(denied.get("denied")).toBe("true")
    expect(denied.has("ticket")).toBe(false)
  })
})
