<template>
  <div class="page">
    <div class="d-flex align-center ga-2 pa-2">
      <v-spacer />

      <v-select
        v-model="appStore.notesView"
        class="notes-view__mode flex-grow-0"
        density="compact"
        hide-details
        :items="views"
        :label="t('view')"
        :prepend-inner-icon="viewIcons[appStore.notesView]"
        variant="outlined"
      />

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

    <div class="notes-view__scroll flex-grow-1">
      <!-- Pulling down syncs, on touch screens; it replaces the browser's own pull to reload -->
      <v-pull-to-refresh class="notes-view__pull" :disabled="!touch || dragging" @load="pullToSync">
        <div class="px-2 pb-4">
          <!-- Pinned notes come first, in a grid of their own, so a drag can't move a note between the two -->
          <template v-if="notes.length > 0">
            <NotesGrid
              v-if="pinnedNotes.length > 0"
              :class="{ 'mb-4': otherNotes.length > 0 }"
              :notes="pinnedNotes"
              :show-groups="groupId === undefined"
              :view="appStore.notesView"
              @drag="value => dragging = value"
            />

            <NotesGrid
              v-if="otherNotes.length > 0"
              :notes="otherNotes"
              :show-groups="groupId === undefined"
              :view="appStore.notesView"
              @drag="value => dragging = value"
            />
          </template>

          <v-empty-state v-else-if="notesStore.loaded" icon="mdi-note-multiple-outline" :text="groupId === undefined ? t('empty') : t('emptyGroup')" />
        </div>
      </v-pull-to-refresh>
    </div>

    <NoteEditorDialog :group-id="groupId" />
  </div>
</template>

<script setup lang="ts">
  import type { NoteType } from "@/models/api.ts"
  import { useMediaQuery } from "@vueuse/core"
  import { useDisplay } from "vuetify/framework"
  import { useNoteDialog } from "@/composables/useNoteDialog.ts"
  import { type NotesViewMode, useAppStore } from "@/stores/app.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { useSyncStore } from "@/stores/sync.ts"

  const props = defineProps<{
    // Shows only this group's notes, and new notes go into it
    groupId?: string
  }>()

  const { t } = useI18n()
  const { mobile } = useDisplay()
  const appStore = useAppStore()
  const notesStore = useNotesStore()
  const { openNew } = useNoteDialog()
  const syncStore = useSyncStore()
  // Pull to sync is for touch screens; the component would also follow mouse drags
  const touch = useMediaQuery("(pointer: coarse)")
  // A note is being dragged, which mustn't pull the page
  const dragging = ref(false)

  // The home page leaves out the groups hidden from it
  const notes = computed(() => props.groupId === undefined ? notesStore.homeNotes : notesStore.liveNotes.filter(note => note.groupId === props.groupId))
  const pinnedNotes = computed(() => notes.value.filter(note => note.pinned))
  const otherNotes = computed(() => notes.value.filter(note => !note.pinned))

  const viewIcons: Record<NotesViewMode, string> = {
    card: "mdi-view-grid-outline",
    continuous: "mdi-view-agenda-outline"
  }

  // Vuetify hands each item's props to its list item
  const views = computed(() => (Object.keys(viewIcons) as NotesViewMode[]).map(view => ({
    title: t(`views.${view}`),
    value: view,
    props: { prependIcon: viewIcons[view] }
  })))

  const actions = computed(() => [
    { type: "Text" as NoteType, icon: "mdi-note-plus-outline", text: t("newNote"), color: "primary" },
    { type: "Checklist" as NoteType, icon: "mdi-checkbox-marked-outline", text: t("newChecklist"), color: "secondary" }
  ])

  // The same as the sync button
  async function pullToSync({ done }: { done: () => void }) {
    try {
      await syncStore.syncNow()
    } finally {
      done()
    }
  }
</script>

<style scoped>
  .notes-view__mode {
    width: 180px;
  }

  /* Contained, so the browser doesn't reload the page when a pull goes past the top */
  .notes-view__scroll {
    min-height: 0;
    overflow-y: auto;
    overscroll-behavior-y: contain;
  }

  /* Pull to sync only finds a scroll area that has a scrollbar when it mounts; touch screens draw no gutter for it */
  @media (pointer: coarse) {
    .notes-view__scroll {
      overflow-y: scroll;
    }
  }

  /* The whole area can be pulled, also below a short list */
  .notes-view__pull {
    min-height: 100%;
  }
</style>

<i18n lang="json" locale="en">
{
  "newNote": "New note",
  "newChecklist": "New checklist",
  "empty": "No notes yet.",
  "emptyGroup": "No notes in this group yet.",
  "view": "View",
  "views": {
    "card": "Card",
    "continuous": "Continuous"
  }
}
</i18n>

<i18n lang="json" locale="hu">
{
  "newNote": "Új jegyzet",
  "newChecklist": "Új teendőlista",
  "empty": "Még nincsenek jegyzetek.",
  "emptyGroup": "Ebben a csoportban még nincsenek jegyzetek.",
  "view": "Nézet",
  "views": {
    "card": "Kártya",
    "continuous": "Folyamatos"
  }
}
</i18n>
