<template>
  <Tooltip location="bottom" :text="state.text">
    <template #activator="{ props }">
      <v-btn :aria-label="state.text" v-bind="props" :icon="state.icon" @click="syncStore.syncNow()" />
    </template>
  </Tooltip>
</template>

<script setup lang="ts">
  import { useOnline, useTimeoutFn } from "@vueuse/core"
  import { useNotesStore } from "@/stores/notes.ts"
  import { useSyncStore } from "@/stores/sync.ts"

  // How long everything has to stay synced before the icon says so (ms)
  const SETTLE_AFTER = 1000

  const { t } = useI18n()
  const syncStore = useSyncStore()
  const notesStore = useNotesStore()
  const online = useOnline()

  // The changes waiting to sync, as shown. While someone types, every short pause is a sync of its own, and the icon would change with each of them:
  // the changes count as synced once no other follows, or at once after a sync that is shown.
  const waitingCount = ref(notesStore.unsyncedCount)
  const settle = useTimeoutFn(() => {
    waitingCount.value = 0
  }, SETTLE_AFTER, { immediate: false })
  watch([() => notesStore.unsyncedCount, () => syncStore.shownStatus], ([count, status]) => {
    settle.stop()
    if (count > 0 || status === "syncing") {
      waitingCount.value = count
    } else {
      settle.start()
    }
  })

  const state = computed(() => {
    if (syncStore.shownStatus === "syncing") {
      return { icon: "mdi-cloud-sync-outline", text: t("syncing") }
    }

    if (!online.value || syncStore.shownStatus === "offline") {
      return { icon: "mdi-cloud-off-outline", text: t("offline", notesStore.unsyncedCount) }
    }

    if (syncStore.shownStatus === "error") {
      return { icon: "mdi-cloud-alert-outline", text: t("error") }
    }

    if (notesStore.rejectedCount > 0) {
      return { icon: "mdi-cloud-alert-outline", text: t("rejected", notesStore.rejectedCount) }
    }

    if (waitingCount.value > 0) {
      return { icon: "mdi-cloud-upload-outline", text: t("pending", waitingCount.value) }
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
