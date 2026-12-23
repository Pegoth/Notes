<template>
  <!-- The editor's line about a received note, with what is left to decide once it is no longer shared -->
  <div class="shared-note-bar">
    <SharedByLabel :shared-by="sharedBy" />

    <template v-if="sharedBy.ended">
      <v-spacer />

      <ConfirmDialog
        confirm-color="primary"
        confirm-icon="mdi-note-check-outline"
        :confirm-text="t('adopt')"
        :title="t('adoptTitle')"
        @confirm="adopt"
      >
        <template #activator="{ props: confirmProps }">
          <v-btn
            color="primary"
            :disabled="!online"
            :loading="adopting"
            size="small"
            :text="t('adopt')"
            variant="tonal"
            v-bind="confirmProps"
          />
        </template>

        {{ t("adoptMessage", { name: sharedBy.userName }) }}
      </ConfirmDialog>
    </template>
  </div>
</template>

<script setup lang="ts">
  import type { SharedByData } from "@/models/api.ts"
  import { useOnline } from "@vueuse/core"
  import { useNotesStore } from "@/stores/notes.ts"

  const props = defineProps<{
    noteId: string
    sharedBy: SharedByData
  }>()

  const { t } = useI18n()
  const notesStore = useNotesStore()
  const online = useOnline()
  const adopting = ref(false)

  async function adopt() {
    adopting.value = true
    try {
      await notesStore.adoptNote(props.noteId)
    } finally {
      adopting.value = false
    }
  }
</script>

<style scoped>
  .shared-note-bar {
    align-items: center;
    display: flex;
    flex-wrap: wrap;
    gap: 8px;
    padding: 4px 16px 8px;
  }
</style>

<i18n lang="json" locale="en">
{
  "adopt": "Adopt",
  "adoptTitle": "Adopt this note",
  "adoptMessage": "Make this a normal note of your own? You can then edit and share it like any other. {name} doesn't see what you change in it."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "adopt": "Megtartás",
  "adoptTitle": "A jegyzet megtartása",
  "adoptMessage": "Legyen ez az Ön saját, szokásos jegyzete? Ezután ugyanúgy szerkesztheti és megoszthatja, mint a többit. {name} nem látja, amit módosít benne."
}
</i18n>
