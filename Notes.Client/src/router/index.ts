import { createRouter, createWebHistory } from "vue-router"
import { routes } from "vue-router/auto-routes"

// The app is always hosted at the root of its (sub)domain, because of the service worker scope and the cookie path
const router = createRouter({
  history: createWebHistory("/"),
  routes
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
