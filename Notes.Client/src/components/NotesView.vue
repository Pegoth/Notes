<template>
  <div class="page">
    <div class="d-flex align-center ga-2 pa-2">
      <!-- Takes the room the buttons leave -->
      <v-text-field
        v-model="filter"
        class="notes-view__filter"
        clearable
        density="compact"
        hide-details
        :label="t('filter')"
        prepend-inner-icon="mdi-magnify"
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

    <!-- The Dashboard view puts its drawer beside the notes area -->
    <div class="notes-view__body">
      <div ref="scroll" class="notes-view__scroll">
        <!-- Pulling down syncs, on touch screens; it replaces the browser's own pull to reload -->
        <v-pull-to-refresh class="notes-view__pull" :disabled="!touch || dragging" @load="pullToSync">
          <div class="px-2 pb-4">
            <!-- Pinned notes come first, in a grid of their own, so a drag can't move a note between the two -->
            <!-- The dashboard places every note itself, pinned or not; filtering and narrow screens show the card view -->
            <DashboardGrid
              v-if="dashboard && notes.length > 0"
              :dashboard="dashboard"
              :drawer-target="drawerTarget"
              :height="scrollHeight - DASHBOARD_BOTTOM"
              :notes="notes"
              :page="groupId ?? null"
              :show-groups="groupId === undefined"
              @drag="value => dragging = value"
            />

            <template v-else-if="notes.length > 0">
              <NotesGrid
                v-if="pinnedNotes.length > 0"
                :class="{ 'mb-4': otherNotes.length > 0 }"
                :highlight="terms"
                :notes="pinnedNotes"
                :show-groups="groupId === undefined"
                :view="gridView"
                @drag="value => dragging = value"
              />

              <NotesGrid
                v-if="otherNotes.length > 0"
                :highlight="terms"
                :notes="otherNotes"
                :show-groups="groupId === undefined"
                :view="gridView"
                @drag="value => dragging = value"
              />
            </template>

            <v-empty-state v-else-if="terms.length > 0 && pageNotes.length > 0" icon="mdi-magnify" :text="t('noMatch')" />

            <v-empty-state v-else-if="notesStore.loaded" icon="mdi-note-multiple-outline" :text="groupId === undefined ? t('empty') : t('emptyGroup')" />
          </div>
        </v-pull-to-refresh>
      </div>

      <div v-if="dashboard && notes.length > 0" ref="drawer" class="notes-view__drawer" />
    </div>

    <NoteEditorDialog :group-id="groupId" />
  </div>
</template>

<script setup lang="ts">
  import type { NoteType } from "@/models/api.ts"
  import { refDebounced, useElementSize, useMediaQuery } from "@vueuse/core"
  import { useDisplay } from "vuetify/framework"
  import { useNoteDialog } from "@/composables/useNoteDialog.ts"
  import { useAppStore } from "@/stores/app.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { useSyncStore } from "@/stores/sync.ts"
  import { noteMatches, parseQuery } from "@/utils/noteSearch.ts"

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
  // The Dashboard view needs room for its columns
  const wide = useMediaQuery("(min-width: 600px)")
  // The visible notes area, which the dashboard's rows fill
  const { height: scrollHeight } = useElementSize(useTemplateRef("scroll"))
  // Where the dashboard puts its drawer
  const drawerTarget = useTemplateRef("drawer")
  // The padding below the notes
  const DASHBOARD_BOTTOM = 16

  // Only on this page: it is empty again on another page or group. Clearing makes it null.
  const filter = ref<string | null>("")
  // The list follows a pause in typing, not every key
  const appliedFilter = refDebounced(filter, 150)
  const terms = computed(() => parseQuery(appliedFilter.value ?? ""))
  watch(() => props.groupId, () => {
    filter.value = ""
  })

  // The home page leaves out the groups hidden from it
  const pageNotes = computed(() => props.groupId === undefined ? notesStore.homeNotes : notesStore.liveNotes.filter(note => note.groupId === props.groupId))
  // Whole notes, in their usual order
  const notes = computed(() => terms.value.length === 0 ? pageNotes.value : pageNotes.value.filter(note => noteMatches(note, terms.value)))
  // The dashboard this device shows, when the Dashboard view can be shown
  const dashboard = computed(() => appStore.notesView === "dashboard" && wide.value && terms.value.length === 0 ? notesStore.currentDashboard : undefined)
  // The notes grids stand in for the Dashboard view with the card view
  const gridView = computed(() => appStore.notesView === "dashboard" ? "card" : appStore.notesView)
  const pinnedNotes = computed(() => notes.value.filter(note => note.pinned))
  const otherNotes = computed(() => notes.value.filter(note => !note.pinned))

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
  /* Grows into the room the buttons leave, and shrinks on a narrow screen */
  .notes-view__filter {
    flex: 1 1 0;
    min-width: 0;
  }

  .notes-view__body {
    display: flex;
    flex: 1 1 0;
    min-height: 0;
  }

  /* Contained, so the browser doesn't reload the page when a pull goes past the top */
  .notes-view__scroll {
    flex: 1 1 0;
    min-width: 0;
    overflow-y: auto;
    overscroll-behavior-y: contain;
  }

  .notes-view__drawer {
    display: flex;
    flex: none;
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
  "filter": "Filter",
  "noMatch": "No notes match the filter."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "newNote": "Új jegyzet",
  "newChecklist": "Új teendőlista",
  "empty": "Még nincsenek jegyzetek.",
  "emptyGroup": "Ebben a csoportban még nincsenek jegyzetek.",
  "filter": "Szűrés",
  "noMatch": "Egy jegyzet sem felel meg a szűrésnek."
}
</i18n>
