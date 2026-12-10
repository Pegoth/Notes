<template>
  <VueDraggable
    v-model="list"
    :animation="150"
    class="notes-grid"
    :delay="200"
    :delay-on-touch-only="true"
    ghost-class="notes-grid__ghost"
    handle=".note-card__handle"
    @end="onEnd"
    @start="onStart"
    @update="onUpdate"
  >
    <NoteCard
      v-for="note in list"
      :key="note.id"
      :group-name="showGroups && note.groupId ? groupNames.get(note.groupId) : undefined"
      :note="note"
    />
  </VueDraggable>
</template>

<script setup lang="ts">
  import type { NoteRecord } from "@/db/database.ts"
  import { type DraggableEvent, VueDraggable } from "vue-draggable-plus"
  import { useNotesStore } from "@/stores/notes.ts"
  import { keyForDrop } from "@/sync/keys.ts"

  const props = defineProps<{
    // Live notes in display order
    notes: NoteRecord[]
    // Show each note's group (the home page)
    showGroups?: boolean
  }>()

  const notesStore = useNotesStore()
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
  }

  // The library has already moved the note in `list`; its new neighbours give the new key
  function onUpdate(event: DraggableEvent<NoteRecord>) {
    const index = event.newIndex
    const note = index === undefined ? undefined : list.value[index]
    if (index === undefined || !note) {
      return
    }

    const sortKey = keyForDrop(list.value, notesStore.liveNotes, index)
    if (sortKey !== undefined) {
      void notesStore.updateNote(note.id, { sortKey })
    }
  }

  function onEnd() {
    dragging = false
    if (stale) {
      stale = false
      list.value = props.notes
    }
  }
</script>

<style scoped>
  .notes-grid {
    align-items: start;
    display: grid;
    gap: 16px;
    grid-template-columns: repeat(auto-fill, minmax(260px, 1fr));
  }

  .notes-grid :deep(.notes-grid__ghost) {
    opacity: 0.4;
  }
</style>
