<template>
  <v-dialog v-model="visible" max-width="100%" scrollable width="640px">
    <v-card>
      <v-toolbar>
        <template #title>{{ t("title") }}</template>

        <template #append>
          <v-btn :aria-label="t('close')" flat icon="mdi-close" @click="visible = false" />
        </template>
      </v-toolbar>

      <v-card-text>
        <p v-if="!online" class="mb-4 text-medium-emphasis">{{ t("offline") }}</p>

        <v-form :key="formKey" :disabled="!online" @submit.prevent="invite">
          <div class="text-title-medium mb-1">{{ t("people") }}</div>
          <p class="mb-4 text-medium-emphasis">{{ t("peopleText") }}</p>

          <!-- The browser would offer the user's own name -->
          <v-text-field
            v-model="username"
            autocapitalize="off"
            autocomplete="off"
            density="comfortable"
            :label="t('userName')"
            :maxlength="MAX_USER_NAME_LENGTH"
            prepend-inner-icon="mdi-account-plus-outline"
            :rules="[isFilled]"
            spellcheck="false"
            validate-on="submit lazy"
            variant="outlined"
          />

          <ShareOptionFields v-model:can-edit="canEdit" v-model:end="end" />

          <div class="d-flex justify-end mt-3">
            <v-btn
              color="primary"
              :disabled="!online"
              :loading="inviting"
              prepend-icon="mdi-send-outline"
              :text="t('invite')"
              type="submit"
              variant="tonal"
            />
          </div>
        </v-form>

        <p v-if="failed && !shares && online" class="d-flex align-center ga-2 mt-4">
          {{ t("loadFailed") }}
          <v-btn prepend-icon="mdi-refresh" :text="t('retry')" variant="text" @click="load" />
        </p>

        <template v-else-if="people.length > 0">
          <v-divider class="mt-4" />
          <ShareList class="mx-n4" :disabled="!online" :people="people" @changed="load" />
          <p v-if="people.some(share => !share.accepted)" class="text-body-small text-medium-emphasis">{{ t("unknownNames") }}</p>
        </template>
      </v-card-text>
    </v-card>
  </v-dialog>
</template>

<script setup lang="ts">
  import type { SubmitEventPromise } from "vuetify"
  import { useOnline } from "@vueuse/core"
  import { useShares } from "@/composables/useShares.ts"
  import { addAlert } from "@/services/alert.ts"
  import { useApi } from "@/services/api.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { useSyncStore } from "@/stores/sync.ts"
  import { getExpiresAt, newShareEnd } from "@/utils/shareEnd.ts"

  const MAX_USER_NAME_LENGTH = 64

  const visible = defineModel<boolean>({ required: true })

  const props = defineProps<{
    noteId: string
  }>()

  const { t } = useI18n()
  const { sharesApi } = useApi()
  const notesStore = useNotesStore()
  const syncStore = useSyncStore()
  const online = useOnline()
  const { shares, failed, load } = useShares(() => visible.value)
  const formKey = ref(0)
  const username = ref("")
  const canEdit = ref(true)
  const end = ref(newShareEnd())
  const inviting = ref(false)

  const people = computed(() => shares.value?.people.filter(share => share.noteId === props.noteId) ?? [])

  function isFilled(value: string) {
    return !!value.trim() || t("required", { field: t("userName") })
  }

  function reset() {
    username.value = ""
    formKey.value++
  }

  watch(visible, isVisible => {
    if (isVisible) {
      reset()
      canEdit.value = true
      end.value = newShareEnd()
    }
  })

  // A note made just now may not have reached the server yet
  async function isOnServer() {
    const isSynced = () => (notesStore.notes.find(note => note.id === props.noteId)?.serverRevision ?? null) !== null
    return isSynced() || await syncStore.syncNow()
  }

  async function invite(event: SubmitEventPromise) {
    if (!(await event).valid || inviting.value) return

    inviting.value = true
    try {
      if (!await isOnServer()) {
        addAlert({ type: "warning", message: t("notSynced") })
        return
      }

      const name = username.value.trim()
      await sharesApi.invite({ noteId: props.noteId, userName: name, canEdit: canEdit.value, expiresAt: getExpiresAt(end.value) })
      addAlert({ type: "success", message: t("invited", { name }) })
      reset()
      await load()
    } finally {
      inviting.value = false
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "title": "Share note",
  "offline": "You are offline. Sharing needs a connection.",
  "people": "Share with someone",
  "peopleText": "They get an invitation, and a copy of the note that stays the same as yours once they accept. Groups, pins and the order aren't shared.",
  "userName": "User name",
  "invite": "Invite",
  "invited": "{name} was invited.",
  "notSynced": "This note isn't on the server yet. Try again once it is synced.",
  "loadFailed": "The people you share it with couldn't be loaded.",
  "unknownNames": "A name that doesn't exist stays “waiting for an answer” like any other, so nobody can find out who uses this server."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Jegyzet megosztása",
  "offline": "Nincs kapcsolat. A megosztáshoz kapcsolat kell.",
  "people": "Megosztás valakivel",
  "peopleText": "Meghívást kap, és ha elfogadja, a jegyzet nála is megjelenik, és mindig egyezik az Önével. A csoportok, a kitűzés és a sorrend nincs megosztva.",
  "userName": "Felhasználónév",
  "invite": "Meghívás",
  "invited": "Meghívás elküldve: {name}.",
  "notSynced": "Ez a jegyzet még nincs a szerveren. Próbálja újra, ha már szinkronizálva van.",
  "loadFailed": "Nem sikerült betölteni, kikkel osztotta meg.",
  "unknownNames": "Egy nem létező név ugyanúgy „válaszra vár”, mint bármely másik, így senki sem tudhatja meg, kik használják ezt a szervert."
}
</i18n>
