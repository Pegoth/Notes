import type { PasskeyAnswerData, PasskeyOptionsResponse } from "@/models/api.ts"
import i18n from "@/plugins/i18n.ts"
import { addAlert } from "@/services/alert.ts"
import { isNativeApp, nativeInfo } from "@/services/native.ts"

// Passkeys: keys that the device or a password manager keeps for this site, and uses only after the user unlocked it

/**
 * Why there is no answer of a passkey. PasskeyCancelled: also when the time ran out, or when there is no passkey here, which the browser doesn't tell apart.
 * PasskeyNotCreated is the same while adding one.
 */
export type PasskeyErrorCode = "PasskeyCancelled" | "PasskeyNotCreated" | "PasskeyExists" | "PasskeyFailed" | "PasskeyFailedInApp"

export class PasskeyError extends Error {
  readonly code: PasskeyErrorCode
  // The browser's name for it
  readonly reason: string

  constructor(code: PasskeyErrorCode, reason: string, options?: ErrorOptions) {
    super(`${code}: ${reason}`, options)
    this.name = "PasskeyError"
    this.code = code
    this.reason = reason
  }
}

/**
 * Whether passkeys can work on this page: they need https (or localhost), a host name instead of an IP address, and a browser that knows them.
 */
export function isPasskeySite(scope: Pick<Window, "isSecureContext"> & { location: Pick<Location, "hostname"> } = window) {
  const { hostname } = scope.location
  return scope.isSecureContext && !/^[\d.]+$/.test(hostname) && !hostname.startsWith("[")
}

const isSupported = typeof window !== "undefined" &&
  isPasskeySite() &&
  typeof PublicKeyCredential === "function" &&
  typeof PublicKeyCredential.parseCreationOptionsFromJSON === "function" &&
  typeof PublicKeyCredential.parseRequestOptionsFromJSON === "function"

/**
 * Whether passkeys can be used here. Inside the Android app only since the version that lets its page use them.
 */
export const canUsePasskeys = computed(() => isSupported && (!isNativeApp || nativeInfo.value?.supportsPasskeys === true))

/**
 * Has the device make a passkey.
 * @returns What the server stores of it.
 */
export async function createPasskey({ id, options }: PasskeyOptionsResponse): Promise<PasskeyAnswerData> {
  const publicKey = PublicKeyCredential.parseCreationOptionsFromJSON(JSON.parse(options))
  const credential = await ask(() => navigator.credentials.create({ publicKey }), "PasskeyNotCreated")
  const response = credential.response as AuthenticatorAttestationResponse

  return toAnswer(id, credential, {
    clientDataJSON: encode(response.clientDataJSON),
    attestationObject: encode(response.attestationObject),
    transports: response.getTransports?.() ?? []
  })
}

/**
 * Asks the user for a passkey.
 * @returns Its answer, which the server checks.
 */
export async function askForPasskey({ id, options }: PasskeyOptionsResponse): Promise<PasskeyAnswerData> {
  const publicKey = PublicKeyCredential.parseRequestOptionsFromJSON(JSON.parse(options))
  const credential = await ask(() => navigator.credentials.get({ publicKey }), "PasskeyCancelled")
  const response = credential.response as AuthenticatorAssertionResponse

  return toAnswer(id, credential, {
    clientDataJSON: encode(response.clientDataJSON),
    authenticatorData: encode(response.authenticatorData),
    signature: encode(response.signature),
    userHandle: response.userHandle ? encode(response.userHandle) : undefined
  })
}

/**
 * Tells the password manager that the server doesn't have a passkey any more (UnknownPasskey), so it stops offering it. Few browsers can yet.
 */
export async function forgetPasskey(answer: PasskeyAnswerData) {
  try {
    const { id } = JSON.parse(answer.credential) as { id: string }
    await PublicKeyCredential.signalUnknownCredential?.({ rpId: location.hostname, credentialId: id })
  } catch {
    // It only tidies up
  }
}

/**
 * Tells the user why a passkey gave no answer.
 */
export function showPasskeyError(error: PasskeyError) {
  addAlert({ type: "warning", message: getPasskeyErrorText(error), timeout: 15_000 })
}

export function getPasskeyErrorText({ code, reason }: PasskeyError) {
  return i18n.global.t(`errors.${code}`, { reason })
}

// What a closed prompt is reported as
type CancelCode = "PasskeyCancelled" | "PasskeyNotCreated"

async function ask(request: () => Promise<Credential | null>, cancelCode: CancelCode) {
  let credential: Credential | null
  try {
    credential = await request()
  } catch(error) {
    throw toPasskeyError(error, cancelCode)
  }

  if (!credential) {
    throw new PasskeyError(cancelCode, "null")
  }

  return credential as PublicKeyCredential
}

export function toPasskeyError(error: unknown, cancelCode: CancelCode, inApp = isNativeApp) {
  const reason = error instanceof Error || error instanceof DOMException ? error.name : "unknown"
  return new PasskeyError(getCode(reason, cancelCode, inApp), reason, { cause: error })
}

function getCode(reason: string, cancelCode: CancelCode, inApp: boolean): PasskeyErrorCode {
  switch (reason) {
    case "NotAllowedError":
    case "AbortError": {
      return cancelCode
    }
    // Only while adding: the passkeys of the account are sent along
    case "InvalidStateError": {
      return "PasskeyExists"
    }
    // Password managers on Android answer so to a cancelled prompt too. But Android also does when Google can't check that the app belongs to the server.
    case "NotReadableError": {
      return inApp ? "PasskeyFailedInApp" : cancelCode
    }
    default: {
      return inApp ? "PasskeyFailedInApp" : "PasskeyFailed"
    }
  }
}

// By hand instead of the credential's toJSON, which password managers that put themselves in the browser's place may not have. No extensions are asked for.
function toAnswer(id: string, credential: PublicKeyCredential, response: Record<string, string | string[] | undefined>): PasskeyAnswerData {
  return {
    id,
    credential: JSON.stringify({
      id: encode(credential.rawId),
      rawId: encode(credential.rawId),
      type: credential.type,
      authenticatorAttachment: credential.authenticatorAttachment ?? undefined,
      clientExtensionResults: {},
      response
    })
  }
}

// base64url without padding
function encode(buffer: ArrayBuffer) {
  return btoa(Array.from(new Uint8Array(buffer), byte => String.fromCodePoint(byte)).join(""))
    .replaceAll("+", "-")
    .replaceAll("/", "_")
    .replaceAll("=", "")
}
