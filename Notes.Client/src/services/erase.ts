import i18n from "@/plugins/i18n.ts"
import { addAlert } from "@/services/alert.ts"
import { endSession, useApi } from "@/services/api.ts"
import { eraseNativeApp } from "@/services/native.ts"
import { useSessionStore } from "@/stores/session.ts"
import { useSyncStore } from "@/stores/sync.ts"

// Set from the moment the notes are gone until the server knows
const unconfirmedKey = "notes-erase-unconfirmed"

let erasing: Promise<void> | undefined

/**
 * The user asked on another device to delete the notes on this one (401 DeviceErased): deletes them, opens the login page and tells the server.
 * Concurrent calls share one erase. Don't wait for it in the request that got the 401: it waits for the running sync, which may be waiting for that request.
 */
export function eraseDevice(): Promise<void> {
  erasing ??= erase().finally(() => {
    erasing = undefined
  })

  return erasing
}

async function erase() {
  // If this fails or the page is closed, the next request starts it again: the session and the cookie are still there
  await useSyncStore().deleteLocalData(useSessionStore().userId)
  localStorage.setItem(unconfirmedKey, "1")

  await endSession()
  addAlert({ type: "warning", message: i18n.global.t("errors.DeviceErased") })
  await confirmErase()
  // Last, because the Android app resets itself, this page included
  await eraseNativeApp()
}

/**
 * Tells the server that the notes on this device are deleted, unless it knows. It runs again at the next start, and before a login replaces the cookie.
 */
export async function confirmErase() {
  if (!localStorage.getItem(unconfirmedKey)) {
    return
  }

  try {
    await useApi().authApi.erased()
    localStorage.removeItem(unconfirmedKey)
  } catch {
    // Offline: the user's other devices show this one as waiting until then
  }
}
