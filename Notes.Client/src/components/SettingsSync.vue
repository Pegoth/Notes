<template>
  <v-card id="sync" prepend-icon="mdi-cloud-sync-outline" :title="t('title')">
    <v-list>
      <v-list-item prepend-icon="mdi-cloud-upload-outline" :subtitle="t('unsyncedValue', notesStore.unsyncedCount)" :title="t('unsynced')" />

      <v-list-item
        v-if="notesStore.rejectedCount > 0"
        base-color="error"
        prepend-icon="mdi-cloud-alert-outline"
        :subtitle="t('rejectedValue', notesStore.rejectedCount)"
        :title="t('rejected')"
      />

      <v-list-item prepend-icon="mdi-clock-outline" :subtitle="lastSyncText" :title="t('lastSync')" />

      <v-list-item prepend-icon="mdi-harddisk" :subtitle="usageText" :title="t('usage')" />

      <v-list-item
        lines="three"
        :prepend-icon="isStoragePersisted ? 'mdi-database-lock-outline' : 'mdi-database-outline'"
        :subtitle="storageText"
        :title="t('storage')"
      />
    </v-list>

    <v-card-actions>
      <!-- Chrome decides on its own, so asking again can help once the app is installed or used more. The Android app's WebView always says no. -->
      <v-btn
        v-if="isStoragePersisted === false && !isNativeApp"
        color="primary"
        :loading="requesting"
        :text="t('requestPersistence')"
        variant="text"
        @click="requestPersistence"
      />

      <v-spacer />

      <v-btn
        color="primary"
        :loading="syncStore.status === 'syncing'"
        prepend-icon="mdi-sync"
        :text="t('syncNow')"
        variant="tonal"
        @click="syncStore.syncNow()"
      />
    </v-card-actions>
  </v-card>
</template>

<script setup lang="ts">
  import { currentDatabase, MetaKeys } from "@/db/database.ts"
  import { useLiveQuery } from "@/db/useLiveQuery.ts"
  import { isNativeApp } from "@/services/native.ts"
  import {
    isStoragePersisted,
    isStorageSupported,
    refreshStoragePersisted,
    refreshStorageUsage,
    requestPersistentStorage,
    storageUsage
  } from "@/services/storage.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { useSyncStore } from "@/stores/sync.ts"

  const SIZE_UNITS = ["byte", "kilobyte", "megabyte", "gigabyte"] as const

  const { t, d, locale } = useI18n()
  const notesStore = useNotesStore()
  const syncStore = useSyncStore()
  const db = currentDatabase()
  const lastSyncAt = useLiveQuery(async() => (await db.meta.get(MetaKeys.lastSyncAt))?.value as string | undefined, undefined)

  const lastSyncText = computed(() => lastSyncAt.value ? d(new Date(lastSyncAt.value), "shortDateTime") : t("never"))
  const requesting = ref(false)

  const storageText = computed(() => {
    if (!isStorageSupported) {
      return t("storageUnsupported")
    }

    return isStoragePersisted.value ? t("storagePersisted") : t("storageNotPersisted")
  })

  // In the units the device's own storage settings use (1 MB = 1000 kB)
  const usageText = computed(() => {
    if (storageUsage.value === undefined) {
      return t("usageUnknown")
    }

    let value = storageUsage.value
    let unit = 0
    while (value >= 1000 && unit < SIZE_UNITS.length - 1) {
      value /= 1000
      unit++
    }

    return new Intl.NumberFormat(locale.value, {
      style: "unit",
      unit: SIZE_UNITS[unit],
      unitDisplay: "short",
      maximumFractionDigits: unit > 0 && value < 10 ? 1 : 0
    }).format(value)
  })

  void refreshStoragePersisted()
  void refreshStorageUsage()

  async function requestPersistence() {
    requesting.value = true
    try {
      await requestPersistentStorage()
    } finally {
      requesting.value = false
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "title": "Sync",
  "unsynced": "Waiting to sync",
  "unsyncedValue": "Nothing | 1 change | {n} changes",
  "rejected": "Rejected by the server",
  "rejectedValue": "1 change can't be saved until it is edited again | {n} changes can't be saved until they are edited again",
  "lastSync": "Last synced",
  "never": "Not yet",
  "usage": "Space used on this device",
  "usageUnknown": "Unknown",
  "storage": "Local copy of the notes",
  "storagePersisted": "Persistent: it isn't deleted to free up space",
  "storageNotPersisted": "Not persistent: it may be deleted when the device runs low on space. Synced changes are safe on the server.",
  "storageUnsupported": "Can't be made persistent here, so it may be deleted when the device runs low on space. Synced changes are safe on the server.",
  "requestPersistence": "Ask to keep",
  "syncNow": "Sync now"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Szinkronizálás",
  "unsynced": "Szinkronizálásra vár",
  "unsyncedValue": "Semmi | {n} módosítás | {n} módosítás",
  "rejected": "A szerver elutasította",
  "rejectedValue": "{n} módosítás csak újabb szerkesztés után menthető | {n} módosítás csak újabb szerkesztés után menthető",
  "lastSync": "Utolsó szinkronizálás",
  "never": "Még nem volt",
  "usage": "Foglalt hely ezen az eszközön",
  "usageUnknown": "Ismeretlen",
  "storage": "A jegyzetek helyi másolata",
  "storagePersisted": "Tartós: helyfelszabadításkor sem törlődik",
  "storageNotPersisted": "Nem tartós: törlődhet, ha kevés a hely az eszközön. A szinkronizált módosítások a szerveren biztonságban vannak.",
  "storageUnsupported": "Itt nem tehető tartóssá, ezért törlődhet, ha kevés a hely az eszközön. A szinkronizált módosítások a szerveren biztonságban vannak.",
  "requestPersistence": "Megőrzés kérése",
  "syncNow": "Szinkronizálás most"
}
</i18n>
