<template>
  <div class="checklist-preview">
    <div
      v-for="{ item, depth } in entries"
      :key="item.id"
      class="checklist-preview__entry d-flex align-start"
      :class="{ 'text-medium-emphasis': item.checked }"
      :style="{ paddingInlineStart: `${depth * 20}px` }"
    >
      <ChecklistChevron
        v-if="item.children.length > 0"
        class="checklist-preview__control"
        :collapsed="item.collapsed"
        density="comfortable"
        size="small"
        @click="toggleCollapsed(item.id)"
      />

      <!-- A separator entry is only its line, from its indentation to the end of the row -->
      <div v-if="isSeparatorLine(item.text)" class="checklist-preview__separator format-separator" role="separator" />

      <!-- So is a slider entry: there is nothing to tick -->
      <div v-else-if="isSliderOnly(item.text)" class="checklist-preview__slider"><FormattedText :text="item.text" /></div>

      <template v-else>
        <div v-if="nested && item.children.length === 0" class="checklist-preview__control" />

        <ChecklistCheckbox
          :checked="item.checked"
          class="checklist-preview__control"
          density="comfortable"
          size="small"
          @click="toggleChecked(item.id)"
        />

        <!-- Clicking the text ticks the entry too; the checkbox is the control for keyboards and screen readers. Plain text skips FormattedText, which matters in long lists. A separator line or a code block in the text makes it as wide as the row. -->
        <span
          class="checklist-preview__text"
          :class="{ 'text-decoration-line-through': item.checked, 'checklist-preview__text--wide': isWide(item.text) }"
          @click="onTextClick(item.id)"
        ><FormattedText v-if="hasFormatting(item.text)" :text="item.text" /><HighlightedText v-else-if="highlight.length > 0" :text="item.text" /><template v-else>{{ item.text }}</template></span>
      </template>
    </div>

    <!-- A new element for each batch, so the observer reports at once whether the end is still in view -->
    <div v-if="entries.length < total" :key="limit" ref="more" class="checklist-preview__more" />
  </div>
</template>

<script setup lang="ts">
  import type { ChecklistItemData } from "@/models/api.ts"
  import { useIntersectionObserver } from "@vueuse/core"
  import { useHighlight } from "@/composables/useHighlight.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { countVisible, flattenVisible, toggleItemChecked, toggleItemCollapsed } from "@/utils/checklistTree.ts"
  import { hasCodeBlock, hasFormatting, hasSlider, isSeparatorLine, isSliderOnly } from "@/utils/textFormat.ts"

  const props = defineProps<{
    // The note the entries belong to; ticking and collapsing write to it
    noteId: string
    items: ChecklistItemData[]
  }>()

  // Rows are rendered in batches: a 2000-entry checklist added about 380 ms to the notes page when it rendered every row at once
  const BATCH_SIZE = 100

  const notesStore = useNotesStore()
  // The filter's terms on the notes page; plain entries need HighlightedText only while there are some
  const highlight = useHighlight()
  const more = useTemplateRef("more")
  // The rows rendered so far; the next batch comes when the end of the list scrolls into view (in the card or in the page)
  const limit = ref(BATCH_SIZE)

  const entries = computed(() => flattenVisible(props.items, limit.value))
  const total = computed(() => countVisible(props.items))
  // Some entry shown has children, so every row keeps room for a chevron
  const nested = computed(() => entries.value.some(entry => entry.item.children.length > 0))

  useIntersectionObserver(more, ([entry]) => {
    if (entry?.isIntersecting) {
      limit.value += BATCH_SIZE
    }
  }, { rootMargin: "200px" })

  // Computed from the stored record, like every other write, not from what the card shows
  function toggleChecked(id: string) {
    void notesStore.updateNote(props.noteId, note => note.items ? { items: toggleItemChecked(note.items, id) } : {})
  }

  // A click that ends a text selection is for copying, not ticking
  function onTextClick(id: string) {
    if (!globalThis.getSelection()?.toString()) {
      toggleChecked(id)
    }
  }

  // A multi-line entry with a separator line among its lines, or one with a code block or a slider
  function isWide(text: string) {
    return (text.includes("---") && text.split("\n").some(line => isSeparatorLine(line))) || hasCodeBlock(text) || hasSlider(text)
  }

  function toggleCollapsed(id: string) {
    void notesStore.updateNote(props.noteId, note => note.items ? { items: toggleItemCollapsed(note.items, id) } : {})
  }
</script>

<style scoped>
  /* A row is one line of text, spaced like the lines of a text note (16 px text at line height 1.5) */
  .checklist-preview {
    --checklist-row-height: 24px;
    --checklist-control-width: 28px;
  }

  /* Wider controls on touch screens; the entry's text ticks it too */
  @media (pointer: coarse) {
    .checklist-preview {
      --checklist-control-width: 40px;
    }
  }

  /* Rows out of view skip layout and paint, since a card shows every entry */
  .checklist-preview__entry {
    contain-intrinsic-size: auto var(--checklist-row-height);
    content-visibility: auto;
    line-height: 1.5;
  }

  .checklist-preview__control {
    flex: none;
    height: var(--checklist-row-height);
    width: var(--checklist-control-width);
  }

  /* Centred in a row as tall as the others */
  .checklist-preview__separator {
    align-self: center;
    flex: 1 1 0;
  }

  .checklist-preview__entry:has(> .checklist-preview__separator) {
    min-height: var(--checklist-row-height);
  }

  /* From its indentation to the end of the row */
  .checklist-preview__slider {
    flex: 1 1 0;
    min-width: 0;
    padding-inline-start: 2px;
  }

  .checklist-preview__more {
    height: 1px;
  }

  /* Coloured text in a ticked entry is muted like the rest of it */
  .text-medium-emphasis :deep(.formatted-text__colored) {
    opacity: var(--v-medium-emphasis-opacity);
  }

  /* As wide as its text: the rest of the row belongs to the card, which opens the editor on wider screens */
  .checklist-preview__text {
    cursor: pointer;
    flex: 0 1 auto;
    min-width: 0;
    overflow-wrap: anywhere;
    padding-inline-start: 2px;
    white-space: pre-wrap;
  }

  .checklist-preview__text--wide {
    flex-grow: 1;
  }
</style>
