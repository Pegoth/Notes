import { registerSW } from "virtual:pwa-register"

// The service worker. Only production builds register one; in dev the register module is a stub.

// How often an open page looks for a new version
const UPDATE_INTERVAL = 60 * 60 * 1000

/**
 * A new version is installed and waits until the user reloads (ReloadPrompt).
 */
export const needRefresh = ref(false)

let registration: ServiceWorkerRegistration | undefined
let skipWaiting: (() => Promise<void>) | undefined
// Set after a 426: take the new version as soon as it is installed, without asking
let updateWhenReady = false
// The worker this page was loaded from; undefined where there are no workers
const loadedFrom = globalThis.navigator?.serviceWorker?.controller

/**
 * Registers the service worker and looks for new versions when the page becomes visible and once an hour.
 */
export function startServiceWorker() {
  if (skipWaiting) {
    return
  }

  skipWaiting = registerSW({
    immediate: true,
    onNeedRefresh() {
      needRefresh.value = true
      if (updateWhenReady) {
        void applyUpdate()
      }
    },
    onRegisteredSW(_url, registered) {
      if (!registered) {
        return
      }

      registration = registered
      setInterval(checkForUpdate, UPDATE_INTERVAL)
      document.addEventListener("visibilitychange", () => {
        if (document.visibilityState === "visible") {
          void checkForUpdate()
        }
      })
    },
    onRegisterError(error: unknown) {
      console.error("Service worker registration failed", error)
    }
  })
}

async function checkForUpdate() {
  // Offline the check can only fail, and an installing worker is already the new version
  if (!registration || registration.installing || !navigator.onLine) {
    return
  }

  try {
    await registration.update()
  } catch {
    // The server is unreachable; the next check tries again
  }
}

/**
 * Activates the waiting version. The page reloads once it takes control; edits are already in IndexedDB.
 */
export async function applyUpdate() {
  await skipWaiting?.()
}

/**
 * Fetches the new version after the server rejected this one (426), and reloads into it once it is installed.
 * @returns Whether a new version is on its way. False when no service worker controls the page (a reload then fetches the new build) or the server has nothing newer.
 */
export async function updateOutdatedClient(): Promise<boolean> {
  if (!("serviceWorker" in navigator) || !navigator.serviceWorker.controller) {
    return false
  }

  // Another tab has taken the new version already, so there is nothing to install: only this page is still the old one
  if (loadedFrom && navigator.serviceWorker.controller !== loadedFrom) {
    location.reload()
    return true
  }

  const current = await navigator.serviceWorker.getRegistration()
  if (!current) {
    return false
  }

  // A public page doesn't start it
  startServiceWorker()
  updateWhenReady = true
  if (needRefresh.value) {
    await applyUpdate()
    return true
  }

  if (!current.installing && !current.waiting) {
    try {
      await current.update()
    } catch {
      // Unreachable: nothing to update to now
    }
  }

  // onNeedRefresh applies it once installed
  if (current.installing || current.waiting) {
    return true
  }

  updateWhenReady = false
  return false
}
