import type { ShareLinkData } from "@/models/api.ts"

// The server's tokens: 32 bytes in base64url
const TOKEN = /^#[\w-]{43}$/

/**
 * The address of a link. Its secret part comes after a #, which browsers don't send, so no log and no preview of a chat app gets it.
 */
export function getShareLinkAddress({ isPublic, token }: Pick<ShareLinkData, "isPublic" | "token">, origin = location.origin) {
  return `${origin}/${isPublic ? "public" : "share"}#${token}`
}

/**
 * The secret part of the address that a link opened; undefined when it can't be one (cut off by a chat app, for example).
 */
export function getLinkToken(hash: string): string | undefined {
  return TOKEN.test(hash) ? hash.slice(1) : undefined
}
