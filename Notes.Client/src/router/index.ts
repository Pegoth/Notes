import { createRouter, createWebHistory } from "vue-router"
import { routes } from "vue-router/auto-routes"
import { useSessionStore } from "@/stores/session.ts"

declare module "vue-router" {
  interface RouteMeta {
    // Open without a session (set with definePage)
    public?: boolean
    // Only for admins
    admin?: boolean
  }
}

// The app is always hosted at the root of its (sub)domain, because of the service worker scope and the cookie path
const router = createRouter({
  history: createWebHistory("/"),
  routes
})

/**
 * Where the login page continues to: the redirect query, but only a path inside the app, so a link can't send the user elsewhere.
 */
export function getLoginRedirect(redirect: unknown) {
  return typeof redirect === "string" && redirect.startsWith("/") && !redirect.startsWith("//") ? redirect : "/"
}

// Every page needs a cached session user, so it also works offline. The server still checks every request.
router.beforeEach(to => {
  const session = useSessionStore()

  if (to.meta.public) {
    return to.path === "/login" && session.isLoggedIn ? getLoginRedirect(to.query.redirect) : true
  }

  if (!session.isLoggedIn) {
    return { path: "/login", query: { redirect: to.fullPath } }
  }

  if (to.meta.admin && !session.isAdmin) {
    return "/"
  }

  return true
})

// After a deploy, an open tab may request chunks that no longer exist: reload once to get the new build
const reloadFlag = "notes-chunk-reload"

router.onError((error, to) => {
  if (!String(error?.message).includes("Failed to fetch dynamically imported module")) {
    return
  }

  if (localStorage.getItem(reloadFlag)) {
    localStorage.removeItem(reloadFlag)
    return
  }

  localStorage.setItem(reloadFlag, "1")
  location.assign(to.fullPath)
})

router.afterEach(() => localStorage.removeItem(reloadFlag))

export default router
