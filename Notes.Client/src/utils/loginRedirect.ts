/**
 * The login page that leads back to a page of the app. What comes after a # stays there, because a query reaches the server and its logs, and a sharing link has
 * its secret part there.
 */
export function getLoginRoute(fullPath: string) {
  const index = fullPath.indexOf("#")
  return index === -1
    ? { path: "/login" as const, query: { redirect: fullPath } }
    : { path: "/login" as const, query: { redirect: fullPath.slice(0, index) }, hash: fullPath.slice(index) }
}

/**
 * Where the login page continues to: the redirect query, but only a path inside the app, so a link can't send the user elsewhere.
 */
export function getLoginRedirect(redirect: unknown, hash = "") {
  return typeof redirect === "string" && redirect.startsWith("/") && !redirect.startsWith("//") ? redirect + hash : "/"
}
