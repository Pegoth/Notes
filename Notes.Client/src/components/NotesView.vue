<template>
  <div class="page">
    <div class="d-flex ga-2 pa-2">
      <template v-if="mobile">
        <Tooltip v-for="action in actions" :key="action.type" :text="action.text">
          <template #activator="{ props: tooltipProps }">
            <v-btn
              :aria-label="action.text"
              :color="action.color"
              :icon="action.icon"
              :rounded="false"
              v-bind="tooltipProps"
              @click="openNew(action.type)"
            />
          </template>
        </Tooltip>
      </template>

      <template v-else>
        <v-btn
          v-for="action in actions"
          :key="action.type"
          :color="action.color"
          :prepend-icon="action.icon"
          :text="action.text"
          @click="openNew(action.type)"
        />
      </template>
    </div>

    <div class="overflow-y-auto flex-grow-1 px-2 pb-4">
      <NotesGrid v-if="notes.length > 0" :notes="notes" :show-groups="groupId === undefined" />
      <v-empty-state v-else-if="notesStore.loaded" icon="mdi-note-multiple-outline" :text="groupId === undefined ? t('empty') : t('emptyGroup')" />
    </div>

    <NoteEditorDialog :group-id="groupId" />
  </div>
</template>

<script setup lang="ts">
  import type { NoteType } from "@/models/api.ts"
  import { useDisplay } from "vuetify/framework"
  import { useNoteDialog } from "@/composables/useNoteDialog.ts"
  import { useNotesStore } from "@/stores/notes.ts"

  const props = defineProps<{
    // Shows only this group's notes, and new notes go into it
    groupId?: string
  }>()

  const { t } = useI18n()
  const { mobile } = useDisplay()
  const notesStore = useNotesStore()
  const { openNew } = useNoteDialog()

  const notes = computed(() => props.groupId === undefined ? notesStore.liveNotes : notesStore.liveNotes.filter(note => note.groupId === props.groupId))

  const actions = computed(() => [
    { type: "Text" as NoteType, icon: "mdi-note-plus-outline", text: t("newNote"), color: "primary" },
    { type: "Checklist" as NoteType, icon: "mdi-checkbox-marked-outline", text: t("newChecklist"), color: "secondary" }
  ])
</script>

<i18n lang="json" locale="en">
{
  "newNote": "New note",
  "newChecklist": "New checklist",
  "empty": "No notes yet.",
  "emptyGroup": "No notes in this group yet."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "newNote": "Új jegyzet",
  "newChecklist": "Új teendőlista",
  "empty": "Még nincsenek jegyzetek.",
  "emptyGroup": "Ebben a csoportban még nincsenek jegyzetek."
}
</i18n>
