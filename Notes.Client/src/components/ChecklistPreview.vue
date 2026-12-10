<template>
  <div class="checklist-preview">
    <div
      v-for="{ item, depth } in entries"
      :key="item.id"
      class="checklist-preview__entry d-flex align-start"
      :class="{ 'text-medium-emphasis': item.checked }"
      :style="{ paddingInlineStart: `${depth * 20}px` }"
    >
      <!-- The controls stop the click, so the card doesn't open -->
      <ChecklistChevron
        v-if="item.children.length > 0"
        class="checklist-preview__control"
        :collapsed="item.collapsed"
        density="comfortable"
        size="small"
        @click.stop="toggleCollapsed(item.id)"
      />

      <div v-else-if="nested" class="checklist-preview__control" />

      <ChecklistCheckbox
        :checked="item.checked"
        class="checklist-preview__control"
        density="comfortable"
        size="small"
        @click.stop="toggleChecked(item.id)"
      />

      <span class="checklist-preview__text" :class="{ 'text-decoration-line-through': item.checked }">{{ item.text }}</span>
    </div>
  </div>
</template>

<script setup lang="ts">
  import type { ChecklistItemData } from "@/models/api.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { flattenVisible, toggleItemChecked, toggleItemCollapsed } from "@/utils/checklistTree.ts"

  const props = withDefaults(defineProps<{
    // The note the entries belong to; ticking and collapsing write to it
    noteId: string
    items: ChecklistItemData[]
    // At most this many entries are shown
    limit?: number
  }>(), {
    limit: Infinity
  })

  const notesStore = useNotesStore()

  const entries = computed(() => flattenVisible(props.items, props.limit))
  // Some entry shown has children, so every row keeps room for a chevron
  const nested = computed(() => entries.value.some(entry => entry.item.children.length > 0))

  // Computed from the stored record, like every other write, not from what the card shows
  function toggleChecked(id: string) {
    void notesStore.updateNote(props.noteId, note => note.items ? { items: toggleItemChecked(note.items, id) } : {})
  }

  function toggleCollapsed(id: string) {
    void notesStore.updateNote(props.noteId, note => note.items ? { items: toggleItemCollapsed(note.items, id) } : {})
  }
</script>

<style scoped>
  .checklist-preview {
    --checklist-control-size: 28px;
  }

  /* Touch targets of at least 40 px on touch screens */
  @media (pointer: coarse) {
    .checklist-preview {
      --checklist-control-size: 40px;
    }
  }

  .checklist-preview__entry {
    line-height: 1.5;
  }

  .checklist-preview__control {
    flex: none;
    height: var(--checklist-control-size);
    width: var(--checklist-control-size);
  }

  .checklist-preview__text {
    min-width: 0;
    overflow-wrap: anywhere;
    padding-block: calc((var(--checklist-control-size) - 1.5em) / 2);
    padding-inline-start: 2px;
    white-space: pre-wrap;
  }
</style>
