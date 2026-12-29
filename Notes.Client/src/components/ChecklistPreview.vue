<template>
  <!-- The touch listener is bound only where entries can be moved: the browser waits for it before it scrolls -->
  <div ref="root" class="checklist-preview note-text" :class="{ 'checklist-preview--movable': movable }" v-on="movable ? moveListeners : {}">
    <div
      v-for="{ item, depth } in entries"
      :key="item.id"
      class="checklist-preview__entry d-flex align-start"
      :class="{ 'text-medium-emphasis': item.checked, 'checklist-preview__entry--dragging': item.id === draggedId }"
      :data-entry-id="item.id"
      :style="{ paddingInlineStart: `${depth * PREVIEW_INDENT}px` }"
      @pointerdown="onPointerDown($event, item.id, depth)"
    >
      <ChecklistChevron
        v-if="item.children.length > 0"
        class="checklist-preview__chevron"
        :collapsed="item.collapsed"
        density="comfortable"
        size="small"
        @click="toggleCollapsed(item.id)"
      />

      <!-- A separator entry is only its line, from its indentation to the end of the row -->
      <div v-if="isSeparatorLine(item.text)" class="checklist-preview__separator format-separator" role="separator" />

      <!-- So is a slider entry: there is nothing to tick -->
      <div v-else-if="isSliderOnly(item.text)" class="checklist-preview__slider"><FormattedText :text="item.text" :tickable="!readonly" @tick="tickText(item, $event)" /></div>

      <template v-else>
        <div v-if="nested && item.children.length === 0" class="checklist-preview__chevron" />

        <ChecklistCheckbox
          :checked="item.checked"
          class="checklist-preview__checkbox"
          density="comfortable"
          :readonly="readonly"
          size="small"
          @click="toggleChecked(item.id)"
        />

        <!-- Clicking the text ticks the entry too (unless it is read-only), except a link in it; the checkbox is the control for keyboards and screen readers. Plain text skips FormattedText, which matters in long lists. A separator line or a code block in the text makes it as wide as the row. -->
        <span
          class="checklist-preview__text"
          :class="{
            'text-decoration-line-through': item.checked,
            'checklist-preview__text--tickable': !readonly,
            'checklist-preview__text--wide': isWide(item.text)
          }"
          @click="onTextClick($event, item.id)"
        ><FormattedText v-if="hasFormatting(item.text)" :text="item.text" :tickable="!readonly" @tick="tickText(item, $event)" /><HighlightedText v-else-if="highlight.length > 0" :text="item.text" /><template v-else>{{ item.text }}</template></span>
      </template>
    </div>

    <div
      v-if="indicator"
      class="checklist-preview__indicator"
      :style="{ top: `${indicator.top}px`, insetInlineStart: `${indicator.depth * PREVIEW_INDENT}px` }"
    />

    <!-- A new element for each batch, so the observer reports at once whether the end is still in view -->
    <div v-if="!movable && entries.length < total" :key="limit" ref="more" class="checklist-preview__more" />
  </div>
</template>

<script setup lang="ts">
  import type { ChecklistItemData } from "@/models/api.ts"
  import { useIntersectionObserver } from "@vueuse/core"
  import { useHighlight } from "@/composables/useHighlight.ts"
  import { useTicking } from "@/composables/useTicking.ts"
  import { useTreeDrag } from "@/composables/useTreeDrag.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { countVisible, findItem, flattenVisible, itemsEqual, moveItem, setItemText, toggleItemCollapsed, treeDepth } from "@/utils/checklistTree.ts"
  import { hasCodeBlock, hasFormatting, hasSlider, isSeparatorLine, isSliderOnly, toggleTick } from "@/utils/textFormat.ts"
  import { rebaseEdit } from "@/utils/textRebase.ts"

  const props = defineProps<{
    // The note the entries belong to; ticking, moving and collapsing write to it. Without one (a public note) the parent gets the changed entries.
    noteId?: string
    items: ChecklistItemData[]
    // Entries can be dragged by any part of them, after a short hold on touch screens (the editor's preview on phones)
    movable?: boolean
    // Nothing can be ticked: only the note's owner changes it. Collapsing belongs to each user, so that still works
    readonly?: boolean
  }>()

  const emit = defineEmits<{
    // An entry is being dragged, or not any more
    "drag": [dragging: boolean]
    // Entries that belong to no note were changed
    "update:items": [items: ChecklistItemData[]]
  }>()

  // Rows are rendered in batches: a 2000-entry checklist added about 380 ms to the notes page when it rendered every row at once
  const BATCH_SIZE = 100
  // The indentation of one level
  const PREVIEW_INDENT = 20

  const notesStore = useNotesStore()
  const { toggle, moveLater } = useTicking()
  // The filter's terms on the notes page; plain entries need HighlightedText only while there are some
  const highlight = useHighlight()
  const root = useTemplateRef("root")
  const more = useTemplateRef("more")
  // The rows rendered so far; the next batch comes when the end of the list scrolls into view (in the card or in the page)
  const limit = ref(BATCH_SIZE)

  const { draggedId, indicator, startOnHold, onTouchMove } = useTreeDrag({
    container: root,
    indentWidth: PREVIEW_INDENT,
    rows: () => entries.value,
    subtreeDepth: id => {
      const entry = findItem(props.items, id)
      return entry ? treeDepth([entry]) : 1
    },
    drop: (id, position) => {
      if (!itemsEqual(moveItem(props.items, id, position), props.items)) {
        change(items => moveItem(items, id, position))
      }
    }
  })

  // While an entry is dragged, the parent leaves the entries as they are
  watch(draggedId, id => emit("drag", id !== undefined))

  const moveListeners = {
    touchmove: onTouchMove,
    // A long press would open it and cancel the drag
    contextmenu: (event: Event) => event.preventDefault()
  }

  // A drag can go to any row, so movable entries are all rendered. The dragged entry's descendants are hidden.
  const entries = computed(() => flattenVisible(props.items, props.movable ? Infinity : limit.value, draggedId.value))
  const total = computed(() => countVisible(props.items))
  // Some entry shown has children, so every row keeps room for a chevron
  const nested = computed(() => entries.value.some(entry => entry.item.children.length > 0))

  useIntersectionObserver(more, ([entry]) => {
    if (entry?.isIntersecting) {
      limit.value += BATCH_SIZE
    }
  }, { rootMargin: "200px" })

  function onPointerDown(event: PointerEvent, id: string, depth: number) {
    // A slider's track and field have drags and selections of their own
    if (props.movable && !(event.target as Element).closest(".v-slider, .v-field")) {
      startOnHold(event, id, depth)
    }
  }

  // Computed from the stored record, like every other write, not from what the card shows
  function change(edit: (items: ChecklistItemData[]) => ChecklistItemData[]) {
    if (props.noteId) {
      void notesStore.updateNote(props.noteId, note => note.items ? { items: edit(note.items) } : {})
    } else {
      emit("update:items", edit(props.items))
    }
  }

  function toggleChecked(id: string) {
    if (props.readonly) {
      return
    }

    change(items => toggle(items, id))
    if (props.noteId) {
      moveLater(props.noteId, id)
    }
  }

  // A click that ends a text selection is for copying, not ticking
  function onTextClick(event: MouseEvent, id: string) {
    if (!(event.target as Element).closest("a") && !globalThis.getSelection()?.toString()) {
      toggleChecked(id)
    }
  }

  // A tick box in an entry's text, which isn't the entry's own checkbox
  function tickText({ id, text }: ChecklistItemData, place: number) {
    const after = toggleTick(text, place)
    change(items => {
      const current = findItem(items, id)
      return current ? setItemText(items, id, rebaseEdit(text, after, current.text)) : items
    })
  }

  // A multi-line entry with a separator line among its lines, or one with a code block or a slider
  function isWide(text: string) {
    return (text.includes("---") && text.split("\n").some(line => isSeparatorLine(line))) || hasCodeBlock(text) || hasSlider(text)
  }

  function toggleCollapsed(id: string) {
    change(items => toggleItemCollapsed(items, id))
  }
</script>

<style scoped>
  /* A row is one line of text, spaced like the lines of a text note (16 px text at line height 1.5) */
  .checklist-preview {
    --checklist-row-height: 24px;
    --checklist-chevron-width: 28px;
    --checklist-checkbox-width: 28px;
  }

  /* A wider checkbox on touch screens (the entry's text ticks it too), and a narrower chevron, as in the editor */
  @media (pointer: coarse) {
    .checklist-preview {
      --checklist-chevron-width: 24px;
      --checklist-checkbox-width: 36px;
    }
  }

  /* Nothing to select: a long press must start a drag */
  .checklist-preview--movable {
    cursor: grab;
    position: relative;
    -webkit-touch-callout: none;
    user-select: none;
  }

  .checklist-preview__entry--dragging {
    opacity: 0.4;
  }

  .checklist-preview__indicator {
    background-color: rgb(var(--v-theme-primary));
    height: 2px;
    inset-inline-end: 0;
    margin-top: -1px;
    pointer-events: none;
    position: absolute;
  }

  /* Rows out of view skip layout and paint, since a card shows every entry */
  .checklist-preview__entry {
    contain-intrinsic-size: auto var(--checklist-row-height);
    content-visibility: auto;
    line-height: 1.5;
  }

  .checklist-preview__chevron {
    flex: none;
    height: var(--checklist-row-height);
    width: var(--checklist-chevron-width);
  }

  .checklist-preview__checkbox {
    flex: none;
    height: var(--checklist-row-height);
    width: var(--checklist-checkbox-width);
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
    flex: 0 1 auto;
    min-width: 0;
    overflow-wrap: anywhere;
    padding-inline-start: 2px;
    white-space: pre-wrap;
  }

  .checklist-preview__text--tickable {
    cursor: pointer;
  }

  .checklist-preview__text--wide {
    flex-grow: 1;
  }
</style>
