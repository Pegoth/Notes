<template>
  <div
    class="checklist-row d-flex align-start"
    :class="{ 'checklist-row--checked': item.checked, 'checklist-row--dragging': dragging }"
    :data-entry-id="item.id"
  >
    <div :aria-label="t('move')" class="checklist-row__handle d-flex align-center justify-center" role="button" @pointerdown="emit('drag-start', $event, item.id, depth)">
      <!-- Smaller than the row, so the handles of neighbouring rows don't run together -->
      <v-icon icon="mdi-drag-vertical" size="small" />
    </div>

    <div class="checklist-row__indent" :style="{ width: `${depth * INDENT_WIDTH}px` }" />

    <ChecklistChevron
      v-if="item.children.length > 0"
      class="checklist-row__chevron"
      :collapsed="item.collapsed"
      density="comfortable"
      size="small"
      @click="emit('toggle-collapsed', item.id)"
    />

    <div v-else class="checklist-row__chevron" />

    <ChecklistCheckbox :checked="item.checked" class="checklist-row__checkbox" density="comfortable" @click="emit('toggle-checked', item.id)" />

    <!-- The hidden copy of the text in ::after sizes the textarea to its content -->
    <div class="checklist-row__field note-text" :data-value="item.text">
      <textarea
        :aria-label="t('entry')"
        class="checklist-row__input"
        :maxlength="MAX_ITEM_TEXT_LENGTH"
        rows="1"
        :value="item.text"
        @beforeinput="onBeforeInput"
        @input="onInput"
        @keydown="onKeydown"
      />
    </div>

    <v-btn
      :aria-label="t('remove')"
      class="checklist-row__remove"
      icon="mdi-close"
      size="small"
      variant="text"
      @click="emit('remove', item.id, hasModifier($event))"
    />
  </div>
</template>

<script setup lang="ts">
  import type { ChecklistItemData } from "@/models/api.ts"
  import { INDENT_WIDTH } from "@/composables/useTreeDrag.ts"
  import { isCaretOnEdgeLine } from "@/utils/caret.ts"
  import { MAX_ITEM_TEXT_LENGTH } from "@/utils/checklistTree.ts"

  const props = defineProps<{
    item: ChecklistItemData
    // Root entries are at depth 0
    depth: number
    // Shown faded while it is dragged
    dragging?: boolean
  }>()

  // Every event names the entry, so the editor can bind the same handler to every row: a handler made per row would re-render all rows on each change
  const emit = defineEmits<{
    "update:text": [id: string, text: string]
    // Enter: split the entry at the selection; text is what the textarea holds
    "split": [id: string, text: string, start: number, end: number]
    // Backspace at the start: join the entry to the row before; text is what the textarea holds
    "merge": [id: string, text: string]
    // The remove button; confirmed: a modifier key was held, so no confirmation is wanted
    "remove": [id: string, confirmed: boolean]
    // The caret left the first or last line
    "move-focus": [id: string, direction: "up" | "down"]
    // Tab (in) or Shift+Tab (out); start and end are the textarea's selection, to restore if the move loses the focus
    "indent": [id: string, direction: "in" | "out", start: number, end: number]
    "toggle-checked": [id: string]
    "toggle-collapsed": [id: string]
    "drag-start": [event: PointerEvent, id: string, depth: number]
  }>()

  const { t } = useI18n()

  function hasModifier(event: KeyboardEvent | MouseEvent) {
    return event.ctrlKey || event.altKey || event.shiftKey || event.metaKey
  }

  function onKeydown(event: KeyboardEvent) {
    // Keys of a composition, and every key of most Android keyboards (keyCode 229); their Enter and Backspace arrive as beforeinput
    // eslint-disable-next-line unicorn/prefer-keyboard-event-key -- only keyCode says it is an IME key
    if (event.isComposing || event.keyCode === 229) {
      return
    }

    const textarea = event.target as HTMLTextAreaElement
    switch (event.key) {
      case "Enter": {
        event.preventDefault()
        if (hasModifier(event)) {
          insertNewline(textarea)
        } else {
          split(textarea)
        }
        break
      }
      case "Backspace": {
        if (!hasModifier(event) && isAtStart(textarea)) {
          event.preventDefault()
          emit("merge", props.item.id, textarea.value)
        }
        break
      }
      case "Tab": {
        // Ctrl, Alt and Meta with Tab belong to the browser and the system
        if (!event.ctrlKey && !event.altKey && !event.metaKey) {
          // The dialog's focus trap listens on the document and ignores defaultPrevented, so it mustn't see this Tab
          event.preventDefault()
          event.stopPropagation()
          emit("indent", props.item.id, event.shiftKey ? "out" : "in", textarea.selectionStart, textarea.selectionEnd)
        }
        break
      }
      case "ArrowUp":
      case "ArrowDown": {
        const up = event.key === "ArrowUp"
        if (!hasModifier(event) && isCaretOnEdgeLine(textarea, up ? "first" : "last")) {
          event.preventDefault()
          emit("move-focus", props.item.id, up ? "up" : "down")
        }
        break
      }
    }
  }

  // Enter and Backspace from keyboards whose keydown didn't say which key it was
  function onBeforeInput(event: InputEvent) {
    const textarea = event.target as HTMLTextAreaElement
    if (event.inputType === "insertParagraph" || event.inputType === "insertLineBreak") {
      event.preventDefault()
      split(textarea)
    } else if (event.inputType === "deleteContentBackward" && isAtStart(textarea)) {
      event.preventDefault()
      emit("merge", props.item.id, textarea.value)
    }
  }

  // The caret is before the first character, with nothing selected
  function isAtStart(textarea: HTMLTextAreaElement) {
    return textarea.selectionStart === 0 && textarea.selectionEnd === 0
  }

  function split(textarea: HTMLTextAreaElement) {
    emit("split", props.item.id, textarea.value, textarea.selectionStart, textarea.selectionEnd)
  }

  function insertNewline(textarea: HTMLTextAreaElement) {
    const { selectionStart, selectionEnd, value } = textarea
    if (value.length - (selectionEnd - selectionStart) + 1 > MAX_ITEM_TEXT_LENGTH) {
      return
    }

    textarea.setRangeText("\n", selectionStart, selectionEnd, "end")
    emit("update:text", props.item.id, textarea.value)
  }

  function onInput(event: Event) {
    emit("update:text", props.item.id, (event.target as HTMLTextAreaElement).value)
  }
</script>

<style scoped>
  /* A row is one line of text, spaced like the lines of a text note; the controls are as tall as the row. Rows out of view skip layout: with long lists, the dialog's flex layout would otherwise measure every row on each keystroke. */
  .checklist-row {
    --checklist-row-height: 24px;

    contain-intrinsic-size: auto var(--checklist-row-height);
    content-visibility: auto;
    min-height: var(--checklist-row-height);
  }

  .checklist-row:focus-within {
    background-color: rgba(var(--v-theme-on-surface), 0.04);
  }

  .checklist-row--dragging {
    opacity: 0.4;
  }

  .checklist-row__handle {
    color: rgba(var(--v-theme-on-surface), var(--v-medium-emphasis-opacity));
    cursor: grab;
    flex: none;
    height: var(--checklist-row-height);
    touch-action: none;
    width: 24px;
  }

  /* On phones the editor's preview moves the entries instead (ChecklistPreview), which leaves the width to the text */
  @media (max-width: 599.98px) {
    .checklist-row__handle {
      display: none;
    }
  }

  .checklist-row__indent {
    flex: none;
  }

  .checklist-row__chevron {
    flex: none;
    height: var(--checklist-row-height);
    width: var(--checklist-chevron-width);
  }

  .checklist-row__checkbox {
    flex: none;
    height: var(--checklist-row-height);
    width: 40px;
  }

  /* As wide as in the preview on touch screens, so the entries stay in place when a phone switches to moving them */
  @media (max-width: 599.98px) {
    .checklist-row__checkbox {
      width: 36px;
    }
  }

  .checklist-row__field {
    display: grid;
    flex: 1 1 0;
    min-width: 0;
  }

  .checklist-row__field::after {
    content: attr(data-value) " ";
    visibility: hidden;
  }

  .checklist-row__input,
  .checklist-row__field::after {
    border: 0;
    font: inherit;
    grid-area: 1 / 1 / 2 / 2;
    line-height: var(--checklist-row-height);
    margin: 0;
    overflow-wrap: anywhere;
    padding: 0 4px;
    white-space: pre-wrap;
  }

  .checklist-row__input {
    background: transparent;
    color: inherit;
    outline: none;
    overflow: hidden;
    resize: none;
  }

  .checklist-row--checked .checklist-row__input {
    color: rgba(var(--v-theme-on-surface), var(--v-medium-emphasis-opacity));
    text-decoration: line-through;
  }

  .checklist-row__remove {
    flex: none;
    height: var(--checklist-row-height);
    visibility: hidden;
  }

  .checklist-row:hover .checklist-row__remove,
  .checklist-row:focus-within .checklist-row__remove {
    visibility: visible;
  }
</style>

<i18n lang="json" locale="en">
{
  "move": "Move",
  "entry": "Entry",
  "remove": "Remove"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "move": "Áthelyezés",
  "entry": "Elem",
  "remove": "Eltávolítás"
}
</i18n>
