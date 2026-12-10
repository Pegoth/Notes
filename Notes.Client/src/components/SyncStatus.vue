<template>
  <Tooltip location="bottom" :text="state.text">
    <template #activator="{ props }">
      <v-btn :aria-label="state.text" v-bind="props" :icon="state.icon" @click="syncStore.syncNow()" />
    </template>
  </Tooltip>
</template>

<script setup lang="ts">
  import { useOnline } from "@vueuse/core"
  import { useNotesStore } from "@/stores/notes.ts"
  import { useSyncStore } from "@/stores/sync.ts"

  const { t } = useI18n()
  const syncStore = useSyncStore()
  const notesStore = useNotesStore()
  const online = useOnline()

  const state = computed(() => {
    if (syncStore.status === "syncing") {
      return { icon: "mdi-cloud-sync-outline", text: t("syncing") }
    }

    if (!online.value || syncStore.status === "offline") {
      return { icon: "mdi-cloud-off-outline", text: t("offline", notesStore.unsyncedCount) }
    }

    if (syncStore.status === "error") {
      return { icon: "mdi-cloud-alert-outline", text: t("error") }
    }

    if (notesStore.rejectedCount > 0) {
      return { icon: "mdi-cloud-alert-outline", text: t("rejected", notesStore.rejectedCount) }
    }

    if (notesStore.unsyncedCount > 0) {
      return { icon: "mdi-cloud-upload-outline", text: t("pending", notesStore.unsyncedCount) }
    }

    return { icon: "mdi-cloud-check-outline", text: t("synced") }
  })
</script>

<i18n lang="json" locale="en">
{
  "synced": "All changes are synced",
  "syncing": "Syncing…",
  "offline": "Offline. Changes are saved on this device. | Offline. 1 change is waiting to sync. | Offline. {n} changes are waiting to sync.",
  "pending": "No changes are waiting to sync | 1 change is waiting to sync | {n} changes are waiting to sync",
  "error": "Sync failed. It will be retried.",
  "rejected": "No changes were rejected | The server rejected 1 change | The server rejected {n} changes"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "synced": "Minden módosítás szinkronizálva",
  "syncing": "Szinkronizálás…",
  "offline": "Offline. A módosítások ezen az eszközön vannak mentve. | Offline. {n} módosítás vár szinkronizálásra. | Offline. {n} módosítás vár szinkronizálásra.",
  "pending": "Nincs szinkronizálásra váró módosítás | {n} módosítás vár szinkronizálásra | {n} módosítás vár szinkronizálásra",
  "error": "A szinkronizálás nem sikerült. Később újra megpróbálja.",
  "rejected": "Nincs elutasított módosítás | A szerver {n} módosítást elutasított | A szerver {n} módosítást elutasított"
}
</i18n>
