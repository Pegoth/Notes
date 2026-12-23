<template>
  <v-card :loading="!shares && !failed && online" prepend-icon="mdi-share-variant-outline" :subtitle="t('subtitle')" :title="t('title')">
    <v-card-text v-if="!shares" class="d-flex align-center ga-2">
      <template v-if="failed || !online">
        {{ online ? t("loadFailed") : t("offline") }}
        <v-btn
          v-if="online"
          prepend-icon="mdi-refresh"
          :text="t('retry')"
          variant="text"
          @click="load"
        />
      </template>
    </v-card-text>

    <v-card-text v-else-if="notes.length === 0" class="text-medium-emphasis">{{ t("empty") }}</v-card-text>

    <template v-for="(note, index) in notes" v-else :key="note.id">
      <v-divider v-if="index > 0" />

      <div class="settings-sharing__note">
        <span class="settings-sharing__title" :class="{ 'text-medium-emphasis font-italic': !note.title }">{{ note.title || t("untitled") }}</span>

        <Tooltip v-if="note.isHere" location="left" :text="t('share')">
          <template #activator="{ props: tooltipProps }">
            <v-btn
              :aria-label="t('shareOf', { note: note.title || t('untitled') })"
              :disabled="!online"
              icon="mdi-account-plus-outline"
              variant="text"
              v-bind="tooltipProps"
              @click="open(note.id)"
            />
          </template>
        </Tooltip>
      </div>

      <ShareList v-if="note.people.length > 0" :disabled="!online" :people="note.people" @changed="load" />

      <ShareLinkList
        v-if="note.links.length > 0"
        :disabled="!online"
        :links="note.links"
        :public-links="shares.publicLinks"
        @changed="load"
      />
    </template>

    <ShareDialog v-if="openId" v-model="dialogVisible" :note-id="openId" />
  </v-card>

  <v-card v-if="shares" prepend-icon="mdi-account-cancel-outline" :subtitle="t('ignoredText')" :title="t('ignored')">
    <v-list v-if="shares.ignored.length > 0">
      <v-list-item v-for="user in shares.ignored" :key="user.id" prepend-icon="mdi-account-outline">
        <v-list-item-title>{{ user.userName }}</v-list-item-title>
        <v-list-item-subtitle>{{ t("since", { date: d(new Date(user.createdAt), "shortDateTime") }) }}</v-list-item-subtitle>

        <template #append>
          <ConfirmDialog
            confirm-color="primary"
            confirm-icon="mdi-account-check-outline"
            :confirm-text="t('stopIgnoring')"
            :title="t('stopIgnoring')"
            @confirm="stopIgnoring(user)"
          >
            <template #activator="{ props: confirmProps }">
              <v-btn
                :disabled="!online"
                :loading="busyId === user.id"
                size="small"
                :text="t('stopIgnoring')"
                variant="tonal"
                v-bind="confirmProps"
              />
            </template>

            {{ t("stopIgnoringMessage", { name: user.userName }) }}
          </ConfirmDialog>
        </template>
      </v-list-item>
    </v-list>

    <v-card-text v-else class="text-medium-emphasis">{{ t("noneIgnored") }}</v-card-text>
  </v-card>
</template>

<script setup lang="ts">
  import type { IgnoredUserData } from "@/models/api.ts"
  import { useOnline } from "@vueuse/core"
  import { useShares } from "@/composables/useShares.ts"
  import { addAlert } from "@/services/alert.ts"
  import { useApi } from "@/services/api.ts"
  import { useNotesStore } from "@/stores/notes.ts"

  const { t, d } = useI18n()
  const { sharesApi } = useApi()
  const notesStore = useNotesStore()
  const online = useOnline()
  const { shares, failed, load } = useShares(() => online.value)
  const openId = ref<string>()
  const dialogVisible = ref(false)
  const busyId = ref<number>()

  // In the order of the notes. One that this device hasn't pulled yet comes last, without its title
  const notes = computed(() => {
    const people = Map.groupBy(shares.value?.people ?? [], share => share.noteId)
    const links = Map.groupBy(shares.value?.links ?? [], link => link.noteId)
    const missing = new Set([...people.keys(), ...links.keys()])
    const here = notesStore.liveNotes.filter(note => missing.delete(note.id)).map(note => ({ id: note.id, title: note.title.trim(), isHere: true }))
    return [...here, ...[...missing].map(id => ({ id, title: "", isHere: false }))]
      .map(note => ({ ...note, people: people.get(note.id) ?? [], links: links.get(note.id) ?? [] }))
  })

  function open(noteId: string) {
    openId.value = noteId
    dialogVisible.value = true
  }

  // Closed first, so its last changes show here
  watch(dialogVisible, isVisible => {
    if (!isVisible) {
      void load()
    }
  })

  async function stopIgnoring(user: IgnoredUserData) {
    busyId.value = user.id
    try {
      await sharesApi.stopIgnoring(user.id)
      addAlert({ type: "success", message: t("stopped", { name: user.userName }) })
    } finally {
      busyId.value = undefined
      await load()
    }
  }
</script>

<style scoped>
  .settings-sharing__note {
    align-items: center;
    display: flex;
    gap: 8px;
    justify-content: space-between;
    min-height: 48px;
    padding: 4px 16px 0;
  }

  .settings-sharing__title {
    font-weight: 500;
    min-width: 0;
    overflow-wrap: anywhere;
  }
</style>

<i18n lang="json" locale="en">
{
  "title": "Notes you share",
  "subtitle": "With whom, and the links to them",
  "offline": "You are offline. What you share shows again once there is a connection.",
  "loadFailed": "What you share couldn't be loaded.",
  "empty": "You don't share any note. Open one and use its Share button.",
  "untitled": "Untitled note",
  "share": "Share with others",
  "shareOf": "Share “{note}” with others",
  "ignored": "Ignored users",
  "ignoredText": "Their invitations don't reach you, and they aren't told",
  "noneIgnored": "You don't ignore anyone.",
  "since": "Since {date}",
  "stopIgnoring": "Stop ignoring",
  "stopIgnoringMessage": "Get invitations from {name} again? Earlier ones don't come back, and you can only ignore {name} again when they next invite you.",
  "stopped": "New invitations from {name} reach you again."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Megosztott jegyzetei",
  "subtitle": "Kikkel osztja meg őket, és milyen hivatkozásokkal",
  "offline": "Nincs kapcsolat. Amint lesz, újra megjelenik, mit osztott meg.",
  "loadFailed": "Nem sikerült betölteni, mit osztott meg.",
  "empty": "Nem oszt meg egy jegyzetet sem. Nyisson meg egyet, és használja a Megosztás gombját.",
  "untitled": "Cím nélküli jegyzet",
  "share": "Megosztás mással is",
  "shareOf": "Megosztás mással is: „{note}”",
  "ignored": "Mellőzött felhasználók",
  "ignoredText": "A meghívásaik nem jutnak el Önhöz, és erről nem kapnak értesítést",
  "noneIgnored": "Senkit sem mellőz.",
  "since": "{date} óta",
  "stopIgnoring": "Mellőzés vége",
  "stopIgnoringMessage": "Ismét megkapja {name} meghívásait? A korábbiak nem jönnek vissza, és {name} csak a következő meghívásánál mellőzhető újra.",
  "stopped": "{name} új meghívásai ismét eljutnak Önhöz."
}
</i18n>
