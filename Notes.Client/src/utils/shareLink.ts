import type { ShareLinkData } from "@/models/api.ts"

// The server's tokens: 32 bytes in base64url
const TOKEN = /^#[\w-]{43}$/
// The Android app's id, and the name of its own scheme
const APP_ID = "link.pegoth.notes"

/**
 * The address of a link. Its secret part comes after a #, which browsers don't send, so no log and no preview of a chat app gets it.
 */
export function getShareLinkAddress({ isPublic, token }: Pick<ShareLinkData, "isPublic" | "token">, origin = location.origin) {
  return `${origin}/${isPublic ? "public" : "share"}#${token}`
}

/**
 * The address of the button that opens a link in the Android app (its ShareLink.cs). Android gives web addresses only to apps that were built with the name
 * of the server, so this one names the app instead. The browser goes to the fallback when the app is missing or too old.
 */
export function getAppLinkAddress(token: string, origin = location.origin) {
  const link = encodeURIComponent(getShareLinkAddress({ isPublic: false, token }, origin))
  const fallback = encodeURIComponent(`${origin}/share?app=missing#${token}`)
  return `intent://open#Intent;scheme=${APP_ID};package=${APP_ID};S.link=${link};S.browser_fallback_url=${fallback};end`
}

/**
 * The secret part of the address that a link opened; undefined when it can't be one (cut off by a chat app, for example).
 */
export function getLinkToken(hash: string): string | undefined {
  return TOKEN.test(hash) ? hash.slice(1) : undefined
}
