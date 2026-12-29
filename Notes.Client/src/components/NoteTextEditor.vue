<template>
  <!-- The text of a note. Its tables are grids between the text fields; without one it is a single field. -->
  <div
    ref="root"
    class="note-text-editor"
    @beforeinput.capture="onBeforeInput"
    @focusin="settle"
    @keydown.capture="onHistoryKey"
  >
    <div v-for="(part, index) in parts" :key="part.id" :data-part="part.id">
      <TableGrid
        v-if="part.table"
        :ref="grid => setGrid(part.id, grid)"
        :can-redo="history.canRedo.value"
        :can-undo="history.canUndo.value"
        class="mb-1"
        embedded
        :max-length="maxLength - latest.length + part.end - part.start"
        :text="sourceOf(part)"
        @edit-text="editAsText(part)"
        @leave="leaveTable(index, $event)"
        @redo="step('redo')"
        @remove="removeTable(part)"
        @undo="step('undo')"
        @update:text="(source, info) => changePart(part, source, info)"
      />

      <v-textarea
        v-else
        auto-grow
        class="note-text"
        :class="{ 'note-text-editor__part': index > 0, 'note-text-editor__part--before': index < parts.length - 1 }"
        hide-details
        :maxlength="maxLength - latest.length + part.end - part.start"
        :model-value="sourceOf(part)"
        :placeholder="parts.length === 1 ? placeholder : undefined"
        :rows="parts.length === 1 ? 8 : (index === parts.length - 1 ? 3 : 1)"
        variant="plain"
        @keydown="onTextKeydown($event, index)"
        @update:model-value="onTextInput(part, $event)"
      />
    </div>
  </div>
</template>

<script setup lang="ts">
  import type TableGrid from "@/components/TableGrid.vue"
  import { useEventListener } from "@vueuse/core"
  import { addAlert } from "@/services/alert.ts"
  import { isCaretOnEdgeLine } from "@/utils/caret.ts"
  import { insertLine, removeLines } from "@/utils/formatEdit.ts"
  import { emptyTable, findTableTarget, firstCellStart, writeTableText } from "@/utils/tableEdit.ts"
  import { findTables, type TablePlace } from "@/utils/textFormat.ts"
  import { createTextHistory, historyKey, type TextChangeInfo, type TextSelection } from "@/utils/textHistory.ts"
  import { rebaseSelection } from "@/utils/textRebase.ts"

  /**
   * A text field or a grid, and where its text is in the note's.
   */
  interface Part {
    // Stays the same while the others change, so the field that is typed in keeps its element
    id: number
    start: number
    end: number
    table?: boolean
    // A field before or after a table where the note has no line: it gets one when something is typed in it
    extra?: boolean
  }

  const props = defineProps<{
    text: string
    maxLength: number
    placeholder?: string
  }>()

  // Tables are grids; otherwise they are text like everything else. The Table button switches it for the whole note.
  const grids = defineModel<boolean>("grids", { required: true })

  const emit = defineEmits<{
    "update:text": [text: string]
    // Shift+Tab in the first field
    "leave": [event: KeyboardEvent]
  }>()

  const { t } = useI18n()
  const root = useTemplateRef("root")
  // The text comes back from the parent only with its next render
  const latest = shallowRef(props.text)
  // Where the tables start that are text for now although tables are grids: one that is typed by hand, until the caret leaves it
  let asText: number[] = []
  const parts = shallowRef<Part[]>([])
  let nextId = 0

  // The browser's own history knows only one field, so once a table was shown or put in, this one takes over. Before that it only keeps the steps for then.
  const history = createTextHistory()
  let isManaged = false

  const sourceOf = ({ start, end }: Part) => latest.value.slice(start, end)

  // #region Parts
  function splitText(text: string): Omit<Part, "id">[] {
    const tables = grids.value ? findTables(text).filter(({ start }) => !asText.includes(start)) : []
    const result: Omit<Part, "id">[] = []
    let position = 0
    for (const { start, end } of tables) {
      result.push(start > position ? { start: position, end: start - 1 } : { start, end: start, extra: true }, { start, end, table: true })
      // After the line break that follows it
      position = end + 1
    }

    result.push(position > text.length ? { start: text.length, end: text.length, extra: true } : { start: position, end: text.length })
    return result
  }

  // Splits the text again. Parts with the same text at both ends keep their fields, and so do those between them, in their order.
  function refresh(text: string) {
    const older = parts.value.map(part => ({ id: part.id, table: part.table, source: sourceOf(part) }))
    const newer = splitText(text)
    const isSame = (a: number, b: number) => older[a]!.table === newer[b]!.table && older[a]!.source === text.slice(newer[b]!.start, newer[b]!.end)
    let first = 0
    while (first < older.length && first < newer.length && isSame(first, first)) {
      first++
    }

    let last = 0
    while (last < older.length - first && last < newer.length - first && isSame(older.length - 1 - last, newer.length - 1 - last)) {
      last++
    }

    const between = older.slice(first, older.length - last)
    const ids = newer.map((part, index) => {
      if (index < first) {
        return older[index]!.id
      }
      if (index >= newer.length - last) {
        return older[older.length - newer.length + index]!.id
      }

      const same = between.findIndex(old => old.table === part.table)
      return same === -1 ? nextId++ : between.splice(0, same + 1).at(-1)!.id
    })

    latest.value = text
    parts.value = newer.map((part, index) => ({ ...part, id: ids[index]! }))
    isManaged ||= newer.length > 1
  }

  refresh(latest.value)

  const touches = (table: TablePlace, { start, end }: TextSelection) => end >= table.start && start <= table.end

  // Another device, the preview or a dialog changed the text
  watch(() => props.text, async text => {
    if (text === latest.value) {
      return
    }

    const caret = selection()
    const moved = caret && rebaseSelection(latest.value, text, caret.start, caret.end)
    asText = asText.length > 0 && moved ? findTables(text).filter(table => touches(table, moved)).map(table => table.start) : []
    refresh(text)
    await nextTick()
    // The field that had the caret is gone
    if (moved && document.activeElement === document.body) {
      void select(moved)
    }
  })

  // Where the caret goes when the tables were switched here
  let switchedAt: TextSelection | undefined
  watch(grids, () => {
    refresh(latest.value)
    if (switchedAt) {
      void select(switchedAt)
      switchedAt = undefined
    }
  })
  // #endregion

  // #region Changes
  /**
   * Takes over a new text and remembers it for Undo.
   */
  function change(text: string, { from, to, group }: TextChangeInfo) {
    history.record(latest.value, text, from, to, group)
    const ids = parts.value.map(part => part.id).join(" ")
    refresh(text)
    emit("update:text", text)
    return parts.value.map(part => part.id).join(" ") !== ids
  }

  // Where a part's text goes: a field that isn't a line of the note yet becomes one
  function placeOf(part: Part): { start: number, before: string, after: string } {
    if (!part.extra) {
      return { start: part.start, before: "", after: "" }
    }

    return part.start === latest.value.length && latest.value !== "" ? { start: part.start + 1, before: "\n", after: "" } : { start: part.start, before: "", after: "\n" }
  }

  function changePart(part: Part, source: string, { from, to, group }: TextChangeInfo) {
    // The grid's own caret goes on where it is
    const offset = ({ start, end }: TextSelection) => ({ start: part.start + start, end: part.start + end })
    const current = parts.value.find(({ id }) => id === part.id) ?? part
    shiftAsText(current, source.length - (current.end - current.start))
    change(latest.value.slice(0, current.start) + source + latest.value.slice(current.end), { from: offset(from), to: offset(to), group: group && `${part.id}:${group}` })
  }

  function shiftAsText(part: Part, by: number) {
    asText = asText.filter(start => start < part.start || start > part.end).map(start => start > part.end ? start + by : start)
  }

  // What the field that is typed in had selected before
  let typedFrom: TextSelection | undefined

  function onTextInput({ id }: Part, source: string) {
    const part = parts.value.find(part => part.id === id)
    const field = part && fieldOf(part)
    if (!part || !field || source === sourceOf(part)) {
      return
    }

    const { start, before, after } = placeOf(part)
    const inserted = before + source + after
    const text = latest.value.slice(0, part.start) + inserted + latest.value.slice(part.end)
    const to = { start: start + field.selectionStart, end: start + field.selectionEnd }
    const from = typedFrom ?? to
    typedFrom = undefined
    // A table that is typed here stays text until the caret leaves it
    shiftAsText(part, inserted.length - (part.end - part.start))
    if (grids.value) {
      asText.push(...findTables(text).filter(table => table.start >= start && table.end <= start + source.length).map(table => table.start))
    }

    const isTyping = Math.abs(source.length - (part.end - part.start)) === 1
    if (change(text, { from, to, group: isTyping ? `${id}:${source.length > part.end - part.start ? "type" : "delete"}` : undefined })) {
      void select(to)
    }
  }

  // Turns the tables that were typed as text into grids, once the caret has left them
  let isPointerDown = false
  let isComposing = false
  let isPlacing = false
  function settle() {
    const caret = asText.length > 0 && !isPointerDown && !isComposing && !isPlacing ? selection() : undefined
    if (!caret) {
      return
    }

    const starts = new Set(findTables(latest.value).filter(table => touches(table, caret)).map(table => table.start))
    const rest = asText.filter(start => starts.has(start))
    if (rest.length < asText.length) {
      asText = rest
      const isInTable = document.activeElement?.closest(".table-grid")
      refresh(latest.value)
      if (!isInTable) {
        void select(caret)
      }
    }
  }

  useEventListener(document, "selectionchange", settle)
  useEventListener(root, "compositionstart", () => {
    isComposing = true
  })
  useEventListener(root, "compositionend", () => {
    isComposing = false
  })
  useEventListener(root, "pointerdown", () => {
    isPointerDown = true
  })
  useEventListener(document, ["pointerup", "pointercancel"], () => {
    isPointerDown = false
    // The field has its new selection after this event
    setTimeout(settle)
  })
  // #endregion

  // #region The caret
  const tableGrids = new Map<number, InstanceType<typeof TableGrid>>()
  function setGrid(id: number, grid: unknown) {
    if (grid) {
      tableGrids.set(id, grid as InstanceType<typeof TableGrid>)
    } else {
      tableGrids.delete(id)
    }
  }

  const elementOf = (part: Part) => root.value?.querySelector<HTMLElement>(`:scope > [data-part="${CSS.escape(String(part.id))}"]`)
  // Not the hidden copy that v-textarea measures
  const fieldOf = (part: Part) => elementOf(part)?.querySelector<HTMLTextAreaElement>("textarea:not([aria-hidden='true'], .v-textarea__sizer)") ?? undefined
  const partOf = (element: Element | null) => parts.value.find(part => elementOf(part)?.contains(element))

  /**
   * The selection in the note's text; undefined while the focus is elsewhere.
   */
  function selection(): TextSelection | undefined {
    const part = root.value?.contains(document.activeElement) ? partOf(document.activeElement) : undefined
    return part && selectionIn(part)
  }

  function selectionIn(part: Part): TextSelection | undefined {
    const field = part.table ? undefined : fieldOf(part)
    const { start, end } = (part.table ? tableGrids.get(part.id)?.selection() : field && { start: field.selectionStart, end: field.selectionEnd }) ?? {}
    return start === undefined || end === undefined ? undefined : { start: part.start + start, end: part.start + end }
  }

  /**
   * Puts the caret, or a selection in one part, into the note's text.
   */
  async function select({ start, end }: TextSelection) {
    await nextTick()
    const part = parts.value.find(part => start <= part.end && !part.extra) ?? parts.value.at(-1)!
    const range = { start: Math.max(0, start - part.start), end: Math.max(0, Math.min(end, part.end) - part.start) }
    if (part.table) {
      await tableGrids.get(part.id)?.select(range)
      return
    }

    focusField(fieldOf(part), range)
  }

  function focusField(field: HTMLTextAreaElement | undefined, { start, end }: TextSelection) {
    // The focus alone puts the caret somewhere else first
    isPlacing = true
    field?.focus()
    field?.setSelectionRange(start, end)
    isPlacing = false
  }

  function focusPart(index: number, edge: "start" | "end") {
    const field = parts.value[index] && fieldOf(parts.value[index])
    const position = edge === "start" ? 0 : field?.value.length ?? 0
    focusField(field, { start: position, end: position })
  }

  // There is always a field before and after a table
  function leaveTable(index: number, direction: "up" | "down") {
    focusPart(direction === "up" ? index - 1 : index + 1, direction === "up" ? "end" : "start")
  }

  // Goes over the edge of a field into the table beside it; false when there is none
  function enterTable(index: number, direction: "up" | "down", column?: number): boolean {
    const part = parts.value[direction === "up" ? index - 1 : index + 1]
    const grid = part?.table ? tableGrids.get(part.id) : undefined
    void (direction === "up" ? grid?.focusLast(column) : grid?.focusFirst())
    return grid !== undefined
  }

  function onTextKeydown(event: KeyboardEvent, index: number) {
    // eslint-disable-next-line unicorn/prefer-keyboard-event-key -- only keyCode says it is an IME key
    if (event.isComposing || event.keyCode === 229 || event.ctrlKey || event.altKey || event.metaKey) {
      return
    }

    if (event.key === "Tab" && event.shiftKey && index === 0) {
      emit("leave", event)
      return
    }

    const field = event.target as HTMLTextAreaElement
    const isAt = (position: number) => field.selectionStart === position && field.selectionEnd === position
    if (event.shiftKey) {
      return
    }

    const isHandled = (event.key === "ArrowDown" && isCaretOnEdgeLine(field, "last") && enterTable(index, "down")) ||
      (event.key === "ArrowUp" && isCaretOnEdgeLine(field, "first") && enterTable(index, "up", 0)) ||
      ((event.key === "ArrowRight" || event.key === "Delete") && isAt(field.value.length) && enterTable(index, "down")) ||
      (event.key === "ArrowLeft" && isAt(0) && enterTable(index, "up")) ||
      (event.key === "Backspace" && isAt(0) && backspace(index))
    if (isHandled) {
      event.preventDefault()
      event.stopPropagation()
    }
  }

  // Before the first character of a field below a table: takes an empty line away, and goes into the table
  function backspace(index: number): boolean {
    const part = parts.value[index]!
    const { start, end, extra } = part
    if (index === 0) {
      return false
    }

    if (start === end && !extra) {
      const caret = { start, end }
      shiftAsText(part, -1)
      // The line break before it, which follows the table
      change(latest.value.slice(0, start - 1) + latest.value.slice(start), { from: caret, to: { start: start - 1, end: start - 1 } })
    }

    // The table is still before it, whatever became of the line
    void nextTick(() => enterTable(index, "up"))
    return true
  }
  // #endregion

  // #region Undo and redo
  function onBeforeInput(event: Event) {
    const { inputType } = event as InputEvent
    typedFrom = selection()
    if (isManaged && (inputType === "historyUndo" || inputType === "historyRedo")) {
      event.preventDefault()
      step(inputType === "historyUndo" ? "undo" : "redo")
      return
    }

    // Backspace from keyboards whose keydown didn't say which key it was
    const part = partOf(event.target as Element)
    const field = event.target as HTMLTextAreaElement
    if (inputType === "deleteContentBackward" && part && !part.table && field.selectionStart === 0 && field.selectionEnd === 0 && backspace(parts.value.indexOf(part))) {
      event.preventDefault()
    }
  }

  function onHistoryKey(event: KeyboardEvent) {
    const direction = isManaged ? historyKey(event) : undefined
    if (direction) {
      event.preventDefault()
      event.stopPropagation()
      step(direction)
    }
  }

  function step(direction: "undo" | "redo") {
    const result = history[direction](latest.value)
    if (!result) {
      return
    }

    asText = asText.length > 0 ? findTables(result.text).filter(table => touches(table, result.selection)).map(table => table.start) : []
    refresh(result.text)
    emit("update:text", result.text)
    // What was taken back began in the empty field beside a table: no cell is at a table's edge
    const { start, end } = result.selection
    const beside = direction === "undo" && start === end ? parts.value.findIndex(part => part.extra && part.start === start) : -1
    if (beside === -1) {
      void select(result.selection)
    } else {
      void nextTick(() => focusPart(beside, "start"))
    }
  }
  // #endregion

  // #region Tables
  // All tables of the note become grids or text, until they are switched back. The caret stays where it is in the text.
  function switchTables(toGrids: boolean, caret: TextSelection) {
    asText = []
    switchedAt = caret
    grids.value = toGrids
  }

  function editAsText(part: Part) {
    const caret = selectionIn(part) ?? { start: part.start, end: part.start }
    // Calculations follow a header that was renamed once its cell is left
    tableGrids.get(part.id)?.leave()
    switchTables(false, caret)
  }

  function removeTable({ start, end }: Part) {
    const { from, to } = removeLines(latest.value, start, end)
    const caret = { start: from, end: from }
    change(latest.value.slice(0, from) + latest.value.slice(to), { from: { start, end: start }, to: caret })
    void select(caret)
  }

  /**
   * The Table button: in a table it switches all tables of the note between grids and text. Elsewhere it makes a table of the lines that are selected in the field, or an empty one
   * after its caret, and goes into its first cell.
   */
  async function toggleTable(field: HTMLTextAreaElement) {
    const part = partOf(field)
    if (part?.table) {
      editAsText(part)
      return
    }

    const caret = part && selectionIn(part)
    if (!caret) {
      return
    }

    // Also with more than one table selected
    if (!grids.value && findTables(latest.value).some(table => touches(table, caret))) {
      switchTables(true, caret)
      return
    }

    // A field beside a table that isn't a line of the note yet is at the table's edge, but not in it
    const isBeside = part.extra && document.activeElement === field
    const target = isBeside ? { ...caret, existing: false, text: writeTableText(emptyTable()) } : findTableTarget(latest.value, caret.start, caret.end)
    if (!target) {
      return
    }

    if (target.existing) {
      // The note starts with it, and nothing had the focus yet
      const grid = parts.value.find(({ table, start }) => table && start === target.start)
      if (grid) {
        editAsText(grid)
        return
      }

      // One that was typed just now
      asText = asText.filter(start => start !== target.start)
      refresh(latest.value)
      void select(caret)
      return
    }

    const edit = insertLine(latest.value, target.start, target.end, target.text)!
    const text = latest.value.slice(0, edit.from) + edit.insert + latest.value.slice(edit.to)
    if (text.length > props.maxLength) {
      addAlert({ type: "warning", message: t("tooLong") })
      return
    }

    if (!grids.value) {
      const cell = edit.from + firstCellStart(edit.insert)
      // The browser's own history doesn't know this change
      isManaged = true
      change(text, { from: caret, to: { start: cell, end: cell } })
      void select({ start: cell, end: cell })
      return
    }

    const start = edit.from + (edit.insert.startsWith("\n") ? 1 : 0)
    shiftAsText(part, text.length - latest.value.length)
    change(text, { from: caret, to: { start, end: start } })
    await nextTick()
    const table = parts.value.find(part => part.table && part.start === start)
    void (table && tableGrids.get(table.id)?.focusFirst())
  }

  defineExpose({
    focus: () => fieldOf(parts.value[0]!)?.focus(),
    firstField: () => fieldOf(parts.value[0]!),
    hasTables: () => parts.value.length > 1,
    toggleTable
  })
  // #endregion
</script>

<style scoped>
  /* The lines of the parts follow each other as in one text, so there is nothing to fade out at the top */
  .note-text-editor__part :deep(.v-field__input) {
    mask-image: none;
    min-height: 32px;
    padding-top: 4px;
  }

  .note-text-editor__part--before :deep(.v-field__input) {
    min-height: 0;
    padding-bottom: 4px;
  }
</style>

<i18n lang="json" locale="en">
{
  "tooLong": "The text would be too long with this change."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "tooLong": "Ezzel a módosítással túl hosszú lenne a szöveg."
}
</i18n>
