<template>
  <v-dialog v-model="visible" max-width="100%" scrollable width="640px">
    <v-card>
      <v-toolbar>
        <template #title>{{ t("title") }}</template>

        <template #append>
          <v-btn :aria-label="t('close')" flat icon="mdi-close" @click="visible = false" />
        </template>
      </v-toolbar>

      <v-tabs v-model="tab" class="flex-shrink-0" color="primary" grow>
        <v-tab prepend-icon="mdi-account-multiple-outline" :text="count(t('people'), people.length)" value="people" />
        <v-tab prepend-icon="mdi-link-variant" :text="count(t('links'), links.length)" value="links" />
      </v-tabs>

      <v-divider />

      <v-card-text>
        <p v-if="!online" class="mb-4 text-medium-emphasis">{{ t("offline") }}</p>

        <v-form v-if="tab === 'people'" :key="formKey" :disabled="!online" @submit.prevent="invite">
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

        <ShareLinkForm
          v-else
          :key="`links-${formKey}`"
          :disabled="!online"
          :note-id="noteId"
          :prepare="prepare"
          :public-links="shares?.publicLinks ?? true"
          @created="onLinkCreated"
        />

        <p v-if="failed && !shares && online" class="d-flex align-center ga-2 mt-4">
          {{ t("loadFailed") }}
          <v-btn prepend-icon="mdi-refresh" :text="t('retry')" variant="text" @click="load" />
        </p>

        <template v-else-if="tab === 'links' && links.length > 0">
          <v-divider class="mt-4" />

          <ShareLinkList
            class="mx-n4"
            :disabled="!online"
            :links="links"
            :public-links="shares?.publicLinks ?? true"
            @changed="load"
          />
        </template>

        <template v-else-if="tab === 'people' && people.length > 0">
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
  const tab = ref<"people" | "links">("people")
  const formKey = ref(0)
  const username = ref("")
  const canEdit = ref(true)
  const end = ref(newShareEnd())
  const inviting = ref(false)

  const people = computed(() => shares.value?.people.filter(share => share.noteId === props.noteId) ?? [])
  const links = computed(() => shares.value?.links.filter(link => link.noteId === props.noteId) ?? [])

  function count(text: string, number: number) {
    return number > 0 ? `${text} (${number})` : text
  }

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
      tab.value = "people"
      canEdit.value = true
      end.value = newShareEnd()
    }
  })

  // A note made just now may not have reached the server yet
  async function prepare() {
    const isSynced = (notesStore.notes.find(note => note.id === props.noteId)?.serverRevision ?? null) !== null
    if (isSynced || await syncStore.syncNow()) {
      return true
    }

    addAlert({ type: "warning", message: t("notSynced") })
    return false
  }

  // The form starts over, and the new link is the first one under it
  async function onLinkCreated() {
    formKey.value++
    await load()
    await nextTick()
    document.querySelector(".share-links")?.scrollIntoView({ behavior: "smooth", block: "nearest" })
  }

  async function invite(event: SubmitEventPromise) {
    if (!(await event).valid || inviting.value) return

    inviting.value = true
    try {
      if (!await prepare()) return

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
  "people": "People",
  "links": "Links",
  "peopleText": "They get an invitation, and a copy of the note that stays the same as yours once they accept. Groups, pins and the order aren't shared.",
  "userName": "User name",
  "invite": "Invite",
  "invited": "{name} was invited.",
  "notSynced": "This note isn't on the server yet. Try again once it is synced.",
  "loadFailed": "How it is shared now couldn't be loaded.",
  "unknownNames": "A name that doesn't exist stays “waiting for an answer” like any other, so nobody can find out who uses this server."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Jegyzet megosztása",
  "offline": "Nincs kapcsolat. A megosztáshoz kapcsolat kell.",
  "people": "Emberek",
  "links": "Hivatkozások",
  "peopleText": "Meghívást kap, és ha elfogadja, a jegyzet nála is megjelenik, és mindig egyezik az Önével. A csoportok, a kitűzés és a sorrend nincs megosztva.",
  "userName": "Felhasználónév",
  "invite": "Meghívás",
  "invited": "Meghívás elküldve: {name}.",
  "notSynced": "Ez a jegyzet még nincs a szerveren. Próbálja újra, ha már szinkronizálva van.",
  "loadFailed": "Nem sikerült betölteni, hogyan van most megosztva.",
  "unknownNames": "Egy nem létező név ugyanúgy „válaszra vár”, mint bármely másik, így senki sem tudhatja meg, kik használják ezt a szervert."
}
</i18n>
