<template>
  <VueDraggable
    v-model="list"
    :animation="150"
    class="notes-grid"
    :class="{ 'notes-grid--continuous': view === 'continuous' }"
    :delay="200"
    :delay-on-touch-only="true"
    ghost-class="notes-grid__ghost"
    handle=".note-card__handle"
    :style="cardSize"
    @end="onEnd"
    @start="onStart"
    @update="onUpdate"
  >
    <NoteCard
      v-for="note in list"
      :key="note.id"
      :full="view === 'continuous'"
      :group-name="showGroups && note.groupId ? groupNames.get(note.groupId) : undefined"
      :note="note"
    />
  </VueDraggable>
</template>

<script setup lang="ts">
  import type { NoteRecord } from "@/db/database.ts"
  import type { NotesViewMode } from "@/stores/app.ts"
  import { type DraggableEvent, VueDraggable } from "vue-draggable-plus"
  import { provideHighlight } from "@/composables/useHighlight.ts"
  import { useAppStore } from "@/stores/app.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { keyForDrop } from "@/sync/keys.ts"
  import { cardSizeStyle } from "@/utils/cardSize.ts"

  const props = defineProps<{
    // Live notes in display order, all pinned or all not
    notes: NoteRecord[]
    // Show each note's group (the home page)
    showGroups?: boolean
    // The filter's terms, highlighted in the notes' text
    highlight?: readonly string[]
    view: NotesViewMode
  }>()

  const emit = defineEmits<{
    // A note drag started (true) or ended (false)
    drag: [dragging: boolean]
  }>()

  const notesStore = useNotesStore()
  const appStore = useAppStore()
  // This device's card size, as custom properties that the cards read too
  const cardSize = computed(() => cardSizeStyle(appStore.cardWidth, appStore.cardHeight))
  provideHighlight(computed(() => props.highlight ?? []))
  // The displayed order. The drag library reorders it on drop, before the new key reaches the database.
  const list = ref<NoteRecord[]>([])
  let dragging = false
  // The notes changed during a drag
  let stale = false

  const groupNames = computed(() => new Map(notesStore.liveGroups.map(group => [group.id, group.name])))

  // Changes that arrive during a drag wait for the drop, so the list doesn't change under the dragged card
  watch(() => props.notes, notes => {
    if (dragging) {
      stale = true
    } else {
      list.value = notes
    }
  }, { immediate: true })

  function onStart() {
    dragging = true
    emit("drag", true)
  }

  // The library has already moved the note in `list`; its new neighbours give the new key
  function onUpdate(event: DraggableEvent<NoteRecord>) {
    if (isCancelled(event)) {
      // The library put the card's element back before reordering `list`, so the old order shows again
      list.value = props.notes
      return
    }

    const index = event.newIndex
    const note = index === undefined ? undefined : list.value[index]
    if (index === undefined || !note) {
      return
    }

    // Pinned and other notes are ordered apart, so only the notes of the same part are neighbours
    const sortKey = keyForDrop(list.value, notesStore.liveNotes.filter(other => other.pinned === note.pinned), index)
    if (sortKey !== undefined) {
      void notesStore.updateNote(note.id, { sortKey })
    }
  }

  function onEnd() {
    dragging = false
    emit("drag", false)
    if (stale) {
      stale = false
      list.value = props.notes
    }
  }

  // Sortable moves the card while it is dragged over the grid and ends a mouse drag on `drop`, or on `dragend` alone when the browser cancelled it: Esc, or a release outside the grid.
  // Sortable sets `originalEvent` on its events, but its typings leave it out.
  function isCancelled(event: DraggableEvent<NoteRecord>) {
    return (event as DraggableEvent<NoteRecord> & { originalEvent?: Event }).originalEvent?.type === "dragend"
  }
</script>

<style scoped>
  .notes-grid {
    align-items: start;
    display: grid;
    gap: 16px;
    /* As many columns as fit at the set width, widened to fill the row, and never wider than the page */
    grid-template-columns: repeat(auto-fill, minmax(min(var(--card-width), 100%), 1fr));
  }

  .notes-grid--continuous {
    grid-template-columns: minmax(0, 1fr);
  }

  .notes-grid :deep(.notes-grid__ghost) {
    opacity: 0.4;
  }
</style>
