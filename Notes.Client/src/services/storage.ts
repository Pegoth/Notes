// Persistent storage (plan §3.10): the browser then keeps the local data even when space runs low

/**
 * Whether the local data is persistent. Undefined until checked, and where the browser doesn't support it.
 */
export const isStoragePersisted = ref<boolean>()

/**
 * Missing outside secure contexts (plain http on a LAN address) and in old browsers.
 */
export const isStorageSupported = "storage" in navigator && "persist" in navigator.storage

/**
 * Reads the current state without asking for anything.
 */
export async function refreshStoragePersisted() {
  if (isStorageSupported) {
    isStoragePersisted.value = await navigator.storage.persisted()
  }
}

/**
 * Asks the browser to keep the local data. Chrome decides on its own, Firefox asks the user.
 */
export async function requestPersistentStorage() {
  if (!isStorageSupported) {
    return
  }

  try {
    isStoragePersisted.value = (await navigator.storage.persisted()) || (await navigator.storage.persist())
  } catch {
    // Treated as not persistent
    isStoragePersisted.value = false
  }
}
