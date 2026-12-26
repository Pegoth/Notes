<template>
  <div ref="root" class="checklist-editor" :class="{ 'checklist-editor--flat': !nested }">
    <!-- The handlers are the same functions for every row (the events carry the id), so a change re-renders only the rows it touches -->
    <ChecklistRow
      v-for="{ item, depth } in rows"
      :key="item.id"
      :depth="depth"
      :dragging="item.id === draggedId"
      :item="item"
      @drag-start="startDrag"
      @indent="indent"
      @merge="merge"
      @move-focus="moveFocus"
      @remove="remove"
      @split="split"
      @toggle-checked="toggleChecked"
      @toggle-collapsed="toggleCollapsed"
      @update:text="setText"
    />

    <div
      v-if="indicator"
      class="checklist-editor__indicator"
      :style="{ top: `${indicator.top}px`, insetInlineStart: `${HANDLE_WIDTH + indicator.depth * INDENT_WIDTH}px` }"
    />

    <v-btn
      block
      class="mt-4"
      prepend-icon="mdi-plus"
      :text="t('add')"
      variant="text"
      @click="add"
    />

    <!-- One dialog for every row, opened by remove(); the empty activator slot keeps ConfirmDialog from showing its own button -->
    <ConfirmDialog v-model="confirmingRemoval" :title="t('deleteTitle')" @confirm="confirmRemoval">
      <template #activator />

      {{ t("deleteMessage", removal.count) }}
    </ConfirmDialog>
  </div>
</template>

<script setup lang="ts">
  import type { ChecklistItemData } from "@/models/api.ts"
  import { v7 as uuidv7 } from "uuid"
  import { useTicking } from "@/composables/useTicking.ts"
  import { INDENT_WIDTH, useTreeDrag } from "@/composables/useTreeDrag.ts"
  import { addAlert } from "@/services/alert.ts"
  import { holdCaret } from "@/utils/caret.ts"
  import {
    countItems,
    findItem,
    flattenVisible,
    indentItem,
    insertItemAfter,
    itemsEqual,
    MAX_CHECKLIST_ITEMS,
    mergeItem,
    moveItem,
    newItem,
    outdentItem,
    removeItem,
    setItemText,
    splitItem,
    toggleItemCollapsed,
    treeDepth
  } from "@/utils/checklistTree.ts"

  // The width of ChecklistRow's drag handle, where the indentation starts
  const HANDLE_WIDTH = 24

  const props = defineProps<{
    items: ChecklistItemData[]
  }>()

  const emit = defineEmits<{
    // Every change is a new tree; the given one is never changed
    "update:items": [items: ChecklistItemData[]]
    // An entry was ticked or unticked, which the last change holds: it may have to move after a while
    "toggled": [id: string]
    // Shift+Tab on a root entry: the focus goes back to the note's title
    "focus-title": []
    // An entry is being dragged, or not any more
    "drag": [dragging: boolean]
  }>()

  defineExpose({ focusFirst, indentEntry })

  const { t } = useI18n()
  const { toggle } = useTicking()
  const root = useTemplateRef("root")
  // The parent's model is reactive. The operations work on the plain tree, so the trees they build hold no proxies and can be stored as they are.
  const tree = computed(() => toRaw(props.items))

  const { draggedId, indicator, start: startDrag } = useTreeDrag({
    container: root,
    rows: () => rows.value,
    subtreeDepth: id => {
      const entry = findItem(tree.value, id)
      return entry ? treeDepth([entry]) : 1
    },
    drop: (id, position) => {
      const moved = moveItem(tree.value, id, position)
      if (!itemsEqual(moved, tree.value)) {
        update(moved)
      }
    }
  })

  // While an entry is dragged, the parent leaves the entries as they are
  watch(draggedId, id => emit("drag", id !== undefined))

  // During a drag the dragged entry's descendants are hidden
  const rows = computed(() => flattenVisible(tree.value, Infinity, draggedId.value))

  // Some entry shown has children, so the rows need room for a chevron
  const nested = computed(() => rows.value.some(row => row.item.children.length > 0))

  function update(items: ChecklistItemData[]) {
    emit("update:items", items)
  }

  function setText(id: string, text: string) {
    update(setItemText(tree.value, id, text))
  }

  // An entry that moves at once loses the focus, which its checkbox has
  async function toggleChecked(id: string) {
    const restoreFocus = root.value ? holdCaret(root.value) : undefined
    update(toggle(tree.value, id))
    emit("toggled", id)
    await nextTick()
    restoreFocus?.()
  }

  function toggleCollapsed(id: string) {
    update(toggleItemCollapsed(tree.value, id))
  }

  function textareaOf(id: string) {
    return root.value?.querySelector<HTMLTextAreaElement>(`[data-entry-id="${CSS.escape(id)}"] textarea`)
  }

  // Focuses an entry's text once it is rendered, with the caret at its start, its end or the given offset
  async function focusEntry(id: string, at: "start" | "end" | number) {
    await nextTick()
    const textarea = textareaOf(id)
    if (!textarea) {
      return
    }

    textarea.focus()
    const position = at === "start" ? 0 : (at === "end" ? textarea.value.length : at)
    textarea.setSelectionRange(position, position)
  }

  // False, with a warning, when the checklist can't take another entry
  function hasRoom() {
    if (countItems(tree.value) < MAX_CHECKLIST_ITEMS) {
      return true
    }

    addAlert({ type: "warning", message: t("tooMany", { n: MAX_CHECKLIST_ITEMS }) })
    return false
  }

  // Tab from the title: focuses the first entry, or adds one to an empty checklist, as "Add entry" does
  function focusFirst() {
    const first = rows.value[0]
    if (first) {
      void focusEntry(first.item.id, "start")
    } else {
      add()
    }
  }

  // Tab and Shift+Tab: indents or unindents the entry (see indentItem and outdentItem). Shift+Tab on a root entry goes to the title instead.
  async function indent(id: string, direction: "in" | "out", start: number, end: number) {
    if (direction === "out" && rows.value.find(row => row.item.id === id)?.depth === 0) {
      emit("focus-title")
      return
    }

    const moved = direction === "in" ? indentItem(tree.value, id) : outdentItem(tree.value, id)
    if (!moved) {
      return
    }

    // The shown rows keep their order, so the textarea normally keeps the focus and the selection; restore them if it didn't
    update(moved)
    await nextTick()
    const textarea = textareaOf(id)
    if (textarea && document.activeElement !== textarea) {
      textarea.focus()
      textarea.setSelectionRange(start, end)
    }
  }

  // The format bar's indent buttons: like Tab and Shift+Tab in the entry's text field, but a root entry stays where it is
  function indentEntry(textarea: HTMLTextAreaElement, direction: "in" | "out") {
    const id = textarea.closest<HTMLElement>("[data-entry-id]")?.dataset.entryId
    if (id !== undefined && (direction === "in" || rows.value.some(row => row.item.id === id && row.depth > 0))) {
      void indent(id, direction, textarea.selectionStart, textarea.selectionEnd)
    }
  }

  // "Add entry": appends an empty entry and focuses it
  function add() {
    if (!hasRoom()) {
      return
    }

    const entry = newItem(uuidv7())
    update(insertItemAfter(tree.value, null, entry))
    void focusEntry(entry.id, "start")
  }

  // Enter: splits the entry at the selection (see splitItem) and puts the caret at the start of the entry that follows
  function split(id: string, text: string, start: number, end: number) {
    if (!hasRoom()) {
      return
    }

    const result = splitItem(tree.value, id, text, start, end, uuidv7())
    update(result.items)
    void focusEntry(result.focusId, "start")
  }

  // Backspace at the start: joins the entry to the row before it and puts the caret where they meet. Does nothing in the first row, or when mergeItem refuses (the entry has children, or the text would be too long).
  function merge(id: string, text: string) {
    const index = rows.value.findIndex(row => row.item.id === id)
    const previous = index > 0 ? rows.value[index - 1]!.item : undefined
    const merged = previous ? mergeItem(tree.value, id, previous.id, text) : undefined
    if (previous && merged) {
      update(merged)
      void focusEntry(previous.id, previous.text.length)
    }
  }

  const confirmingRemoval = ref(false)
  // Kept after the dialog closes, so its text doesn't change while it fades out
  const removal = shallowRef({ id: "", count: 0 })

  // The remove button: deletes the entry with its descendants, after a confirmation unless a modifier key was held or there is nothing to lose (no text, no children)
  function remove(id: string, confirmed: boolean) {
    const entry = findItem(tree.value, id)
    if (!entry) {
      return
    }

    const count = countItems(entry.children)
    if (confirmed || (count === 0 && entry.text.trim() === "")) {
      update(removeItem(tree.value, id))
      return
    }

    removal.value = { id, count }
    confirmingRemoval.value = true
  }

  function confirmRemoval() {
    update(removeItem(tree.value, removal.value.id))
  }

  function moveFocus(id: string, direction: "up" | "down") {
    const index = rows.value.findIndex(row => row.item.id === id)
    const target = rows.value[direction === "up" ? index - 1 : index + 1]
    if (target) {
      void focusEntry(target.item.id, direction === "up" ? "end" : "start")
    }
  }
</script>

<style scoped>
  .checklist-editor {
    --checklist-chevron-width: 24px;

    position: relative;
  }

  /* Only on phones, where the width matters: elsewhere the list would jump when Tab indents its first entry */
  @media (max-width: 599.98px) {
    .checklist-editor--flat {
      --checklist-chevron-width: 0px;
    }
  }

  .checklist-editor__indicator {
    background-color: rgb(var(--v-theme-primary));
    height: 2px;
    inset-inline-end: 0;
    margin-top: -1px;
    pointer-events: none;
    position: absolute;
  }
</style>

<i18n lang="json" locale="en">
{
  "add": "Add entry",
  "tooMany": "A checklist can have at most {n} entries.",
  "deleteTitle": "Delete entry",
  "deleteMessage": "Delete this entry? | Delete this entry and its sub-entry? | Delete this entry and its {n} sub-entries?"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "add": "Elem hozzáadása",
  "tooMany": "Egy teendőlista legfeljebb {n} elemet tartalmazhat.",
  "deleteTitle": "Elem törlése",
  "deleteMessage": "Törli ezt az elemet? | Törli ezt az elemet és a hozzá tartozó alelemet? | Törli ezt az elemet és a hozzá tartozó {n} alelemet?"
}
</i18n>
