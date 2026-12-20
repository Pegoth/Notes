<template>
  <!-- The dashboard's columns across the width; its rows fill the visible height, and the layout may go further down.
       Cards stay where they are put, gaps included; only a card that would overlap another is moved down. -->
  <GridLayout
    v-model:layout="layout"
    class="dashboard-grid"
    :col-num="dashboard.columns"
    :margin="[GAP, GAP]"
    :row-height="rowHeight"
    :vertical-compact="false"
    @layout-updated="onLayoutUpdated"
  >
    <GridItem
      v-for="item in layout"
      :key="item.i"
      drag-allow-from=".note-card__handle"
      :drag-option="dragOption"
      :h="item.h"
      :i="item.i"
      :min-h="1"
      :min-w="1"
      :w="item.w"
      :x="item.x"
      :y="item.y"
      @move="onStart"
      @resize="onStart"
    >
      <NoteCard
        v-if="notesById.get(String(item.i))"
        :group-name="groupNameOf(notesById.get(String(item.i))!)"
        :note="notesById.get(String(item.i))!"
      />
    </GridItem>
  </GridLayout>
</template>

<script setup lang="ts">
  import type { DashboardRecord, NoteRecord } from "@/db/database.ts"
  import { useMediaQuery } from "@vueuse/core"
  import { GridItem, GridLayout, type Layout } from "grid-layout-plus"
  import { provideHighlight } from "@/composables/useHighlight.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { pageTiles, replacePage } from "@/utils/dashboardLayout.ts"

  const props = defineProps<{
    dashboard: DashboardRecord
    // The page's group, or null for the home page
    page: string | null
    // The page's live notes, in their usual order (pinned first): new notes are placed in this order
    notes: NoteRecord[]
    // The height of the visible notes area, in CSS pixels
    height: number
    // Show each note's group (the home page)
    showGroups?: boolean
  }>()

  const emit = defineEmits<{
    // A card is being moved or resized (true), or that ended (false)
    drag: [dragging: boolean]
  }>()

  // The space between cards, and around them
  const GAP = 12
  // A cell is never lower than this, so a card stays usable at 12 rows on a short window
  const MIN_ROW_HEIGHT = 80

  const notesStore = useNotesStore()
  // On touch screens a move starts after a 200 ms hold, as in the card view, so a swipe on the handle still scrolls
  const touch = useMediaQuery("(pointer: coarse)")
  const dragOption = computed(() => touch.value ? { hold: 200 } : {})
  provideHighlight(computed(() => []))

  const notesById = computed(() => new Map(props.notes.map(note => [note.id, note])))
  const groupNames = computed(() => new Map(notesStore.liveGroups.map(group => [group.id, group.name])))

  // The rows and the gaps between them, and above and below them, fill the visible height
  const rowHeight = computed(() => Math.max(MIN_ROW_HEIGHT, Math.floor((props.height - GAP * (props.dashboard.rows + 1)) / props.dashboard.rows)))

  // The library's working copy, which it changes in place while a card moves; the database gets it when a move or resize ends
  const layout = ref<Layout>([])
  let interacting = false
  // The page changed during a move
  let stale = false

  const tiles = computed(() => pageTiles(props.dashboard.items.filter(item => item.page === props.page), props.notes.map(note => note.id), props.dashboard.columns))

  // Changes that arrive during a move wait for its end, so the layout doesn't change under the dragged card
  watch(tiles, value => {
    if (interacting) {
      stale = true
    } else {
      layout.value = value.map(({ noteId, x, y, width, height }) => ({ i: noteId, x, y, w: width, h: height }))
    }
  }, { immediate: true })

  function groupNameOf(note: NoteRecord) {
    return props.showGroups && note.groupId ? groupNames.value.get(note.groupId) : undefined
  }

  function onStart() {
    if (!interacting) {
      interacting = true
      emit("drag", true)
    }
  }

  // The library reports the layout at the end of each move and resize, and also after its own changes, which aren't saved
  function onLayoutUpdated(updated: Layout) {
    if (!interacting) {
      return
    }

    interacting = false
    emit("drag", false)
    const placed = updated.map(item => ({ noteId: String(item.i), x: item.x, y: item.y, width: item.w, height: item.h }))
    void notesStore.updateDashboard(props.dashboard.id, dashboard => ({ items: replacePage(dashboard.items, props.page, placed) }))
    if (stale) {
      stale = false
      layout.value = tiles.value.map(({ noteId, x, y, width, height }) => ({ i: noteId, x, y, w: width, h: height }))
    }
  }
</script>

<style scoped>
  /* The library ships its styles only as SCSS source; these are the rules it needs, in the app's colours */
  .dashboard-grid {
    position: relative;
    transition: height 200ms ease;
  }

  .dashboard-grid :deep(.vgl-item) {
    box-sizing: border-box;
    position: absolute;
    transition: 200ms ease;
    transition-property: left, top, right;
  }

  .dashboard-grid :deep(.vgl-item--transform) {
    left: 0;
    right: auto;
    transition-property: transform;
  }

  .dashboard-grid :deep(.vgl-item--placeholder) {
    background-color: rgb(var(--v-theme-primary));
    opacity: 0.15;
    transition-duration: 100ms;
    user-select: none;
    z-index: 2;
  }

  .dashboard-grid :deep(.vgl-item--dragging),
  .dashboard-grid :deep(.vgl-item--resizing) {
    transition: none;
    user-select: none;
    z-index: 3;
  }

  .dashboard-grid :deep(.vgl-item--no-touch) {
    touch-action: none;
  }

  /* The resize corner, in the card's bottom right corner, beside the move handle */
  .dashboard-grid :deep(.vgl-item__resizer) {
    bottom: 0;
    cursor: se-resize;
    height: 14px;
    position: absolute;
    right: 0;
    touch-action: none;
    width: 14px;
  }

  .dashboard-grid :deep(.vgl-item__resizer)::before {
    border-bottom: 2px solid rgba(var(--v-theme-on-surface), var(--v-medium-emphasis-opacity));
    border-right: 2px solid rgba(var(--v-theme-on-surface), var(--v-medium-emphasis-opacity));
    content: "";
    inset: 0 3px 3px 0;
    position: absolute;
  }

  /* Each card fills its cells, and its content scrolls */
  .dashboard-grid :deep(.note-card) {
    height: 100%;
  }
</style>
