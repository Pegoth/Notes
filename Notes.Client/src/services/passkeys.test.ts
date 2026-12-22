import { afterEach, beforeEach, describe, expect, it, vi } from "vitest"
import { askForPasskey, createPasskey, forgetPasskey, isPasskeySite, PasskeyError, toPasskeyError } from "./passkeys.ts"

vi.mock("@/services/native.ts", () => ({ isNativeApp: false, nativeInfo: { value: undefined } }))

const buffer = (...bytes: number[]) => new Uint8Array(bytes).buffer
const options = { id: "ticket", options: "{\"challenge\":\"AQ\"}" }
const credentials = { create: vi.fn(), get: vi.fn() }
const signalUnknownCredential = vi.fn()

beforeEach(() => {
  vi.stubGlobal("navigator", { credentials })
  vi.stubGlobal("location", { hostname: "notes.example" })
  vi.stubGlobal("PublicKeyCredential", {
    parseCreationOptionsFromJSON: (json: unknown) => ({ created: json }),
    parseRequestOptionsFromJSON: (json: unknown) => ({ requested: json }),
    signalUnknownCredential
  })
})

afterEach(() => {
  vi.unstubAllGlobals()
  vi.resetAllMocks()
})

describe("isPasskeySite", () => {
  it.each([
    ["notes.example", true, true],
    ["localhost", true, true],
    ["1.example", true, true],
    ["notes.example", false, false],
    ["192.168.1.10", true, false],
    ["127.0.0.1", true, false],
    ["[::1]", true, false]
  ])("%s, secure: %s → %s", (hostname, isSecureContext, expected) => {
    expect(isPasskeySite({ isSecureContext, location: { hostname } })).toBe(expected)
  })
})

describe("answers", () => {
  it("sends a new passkey in the form that the server reads", async() => {
    credentials.create.mockResolvedValue({
      rawId: buffer(251, 255, 254),
      type: "public-key",
      authenticatorAttachment: "platform",
      response: { clientDataJSON: buffer(1), attestationObject: buffer(2, 3), getTransports: () => ["internal"] }
    })

    const answer = await createPasskey(options)

    expect(credentials.create).toHaveBeenCalledWith({ publicKey: { created: { challenge: "AQ" } } })
    expect(answer.id).toBe("ticket")
    expect(JSON.parse(answer.credential)).toEqual({
      id: "-__-",
      rawId: "-__-",
      type: "public-key",
      authenticatorAttachment: "platform",
      clientExtensionResults: {},
      response: { clientDataJSON: "AQ", attestationObject: "AgM", transports: ["internal"] }
    })
  })

  // Password managers that replace the browser's own functions leave things out
  it("works without what isn't needed", async() => {
    credentials.create.mockResolvedValue({ rawId: buffer(1), type: "public-key", response: { clientDataJSON: buffer(1), attestationObject: buffer(2) } })
    expect(JSON.parse((await createPasskey(options)).credential)).toEqual({
      id: "AQ",
      rawId: "AQ",
      type: "public-key",
      clientExtensionResults: {},
      response: { clientDataJSON: "AQ", attestationObject: "Ag", transports: [] }
    })

    credentials.get.mockResolvedValue({
      rawId: buffer(1),
      type: "public-key",
      authenticatorAttachment: null,
      response: { clientDataJSON: buffer(1), authenticatorData: buffer(2), signature: buffer(3), userHandle: null }
    })
    expect(JSON.parse((await askForPasskey(options)).credential)).toEqual({
      id: "AQ",
      rawId: "AQ",
      type: "public-key",
      clientExtensionResults: {},
      response: { clientDataJSON: "AQ", authenticatorData: "Ag", signature: "Aw" }
    })
  })

  it("tells the password manager which passkey is gone, where it can", async() => {
    const answer = { id: "ticket", credential: "{\"id\":\"AQ\"}" }
    await forgetPasskey(answer)
    expect(signalUnknownCredential).toHaveBeenCalledWith({ rpId: "notes.example", credentialId: "AQ" })

    signalUnknownCredential.mockRejectedValue(new Error("no"))
    await forgetPasskey(answer)
    vi.stubGlobal("PublicKeyCredential", {})
    await forgetPasskey(answer)
  })
})

describe("failures", () => {
  it.each([
    ["NotAllowedError", "PasskeyCancelled", "PasskeyCancelled"],
    ["AbortError", "PasskeyCancelled", "PasskeyCancelled"],
    ["InvalidStateError", "PasskeyExists", "PasskeyExists"],
    // A cancelled prompt of Bitwarden on Android
    ["NotReadableError", "PasskeyCancelled", "PasskeyFailedInApp"],
    ["SecurityError", "PasskeyFailed", "PasskeyFailedInApp"],
    ["TypeError", "PasskeyFailed", "PasskeyFailedInApp"]
  ])("%s → %s, in the app %s", (name, inBrowser, inApp) => {
    const error = new DOMException("Refused", name)
    expect(toPasskeyError(error, "PasskeyCancelled", false)).toMatchObject({ code: inBrowser, reason: name })
    expect(toPasskeyError(error, "PasskeyCancelled", true)).toMatchObject({ code: inApp, reason: name })
  })

  it("reports a refused and a missing answer", async() => {
    credentials.get.mockRejectedValue(new DOMException("Refused", "NotAllowedError"))
    await expect(askForPasskey(options)).rejects.toBeInstanceOf(PasskeyError)
    await expect(askForPasskey(options)).rejects.toMatchObject({ code: "PasskeyCancelled" })

    credentials.create.mockResolvedValue(null)
    await expect(createPasskey(options)).rejects.toMatchObject({ code: "PasskeyNotCreated" })
  })
})
