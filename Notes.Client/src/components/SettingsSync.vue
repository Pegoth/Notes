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
    </v-list>

    <v-card-actions>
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
  import { useNotesStore } from "@/stores/notes.ts"
  import { useSyncStore } from "@/stores/sync.ts"

  const { t, d } = useI18n()
  const notesStore = useNotesStore()
  const syncStore = useSyncStore()
  const db = currentDatabase()
  const lastSyncAt = useLiveQuery(async() => (await db.meta.get(MetaKeys.lastSyncAt))?.value as string | undefined, undefined)

  const lastSyncText = computed(() => lastSyncAt.value ? d(new Date(lastSyncAt.value), "shortDateTime") : t("never"))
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
  "syncNow": "Szinkronizálás most"
}
</i18n>
