// The request of an AI app that wants to connect, from the address of the consent page

// Why the consent page can't go on: the app isn't known to the server, or its request is wrong
export type ConnectProblem = "client" | "request"

// What the consent page adds to the request, or gets with it
const OWN_PARAMETERS = new Set(["ticket", "denied", "expired", "error"])

const REQUIRED_PARAMETERS = ["client_id", "redirect_uri", "code_challenge"]

export function getConnectProblem(params: URLSearchParams): ConnectProblem | undefined {
  const error = params.get("error")
  if (error !== null) {
    return error === "client" ? "client" : "request"
  }

  return REQUIRED_PARAMETERS.every(p => params.get(p)) && getRedirectHost(params) ? undefined : "request"
}

/**
 * Where the access goes, as the user should see it: the host with its port, or an app's own scheme.
 */
export function getRedirectHost(params: URLSearchParams) {
  try {
    const url = new URL(params.get("redirect_uri") ?? "")
    return url.host || url.protocol
  } catch {
    return ""
  }
}

/**
 * Whether the host is this device.
 */
export function isLoopback(host: string) {
  return /^(?:localhost|127\.0\.0\.1|\[::1\])(?::\d+)?$/.test(host)
}

/**
 * The address that takes the answer: the app's own request with the ticket of an approval, or with a refusal.
 */
export function getAuthorizeUrl(params: URLSearchParams, answer: { ticket: string } | { denied: "true" }) {
  const query = new URLSearchParams([...params].filter(([key]) => !OWN_PARAMETERS.has(key)))
  for (const [key, value] of Object.entries(answer)) {
    query.set(key, value)
  }

  return `/api/OAuth/Authorize?${query}`
}
