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

      <v-list-item
        lines="two"
        :prepend-icon="isStoragePersisted ? 'mdi-database-lock-outline' : 'mdi-database-outline'"
        :subtitle="storageText"
        :title="t('storage')"
      />
    </v-list>

    <v-card-actions>
      <!-- Chrome decides on its own, so asking again can help once the app is installed or used more -->
      <v-btn
        v-if="isStoragePersisted === false"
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
  import { isStoragePersisted, isStorageSupported, refreshStoragePersisted, requestPersistentStorage } from "@/services/storage.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { useSyncStore } from "@/stores/sync.ts"

  const { t, d } = useI18n()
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

  void refreshStoragePersisted()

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
  "storage": "Storage on this device",
  "storagePersisted": "Persistent: the browser won't clear it",
  "storageNotPersisted": "The browser may clear it when space runs low",
  "storageUnsupported": "This browser can't keep it persistently",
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
  "storage": "Tárhely ezen az eszközön",
  "storagePersisted": "Tartós: a böngésző nem törli",
  "storageNotPersisted": "A böngésző törölheti, ha kevés a hely",
  "storageUnsupported": "Ez a böngésző nem tudja tartósan megőrizni",
  "requestPersistence": "Megőrzés kérése",
  "syncNow": "Szinkronizálás most"
}
</i18n>
