<template>
  <!-- A table to type in: a cell shows its result, and its text while it is edited -->
  <div
    ref="root"
    class="table-grid note-text"
    @focusin="focused = true"
    @focusout="onFocusOut"
  >
    <!-- Its buttons and menus don't take the focus (mousedown.prevent), so the cell keeps its selection and a phone its keyboard. In a note its place stays free while it is hidden, so nothing moves. -->
    <div
      ref="bar"
      :aria-label="t('tools')"
      class="table-grid__bar"
      :class="{ 'table-grid__bar--hidden': embedded && !focused }"
      role="toolbar"
    >
      <div v-for="(group, index) in fits ? [historyTools, rowTools, columnTools, cellTools, tableTools] : [historyTools]" :key="index" class="table-grid__group">
        <Tooltip v-for="item in group" :key="item.text" location="top" :text="t(item.text)">
          <template #activator="{ props: tooltipProps }">
            <v-btn
              :active="item.on"
              :aria-label="t(item.text)"
              :aria-pressed="item.on"
              density="comfortable"
              :disabled="item.disabled"
              :icon="item.icon"
              size="small"
              variant="text"
              v-bind="tooltipProps"
              @click="item.run"
              @mousedown.prevent
            />
          </template>
        </Tooltip>
      </div>

      <v-menu v-for="group in menus" :key="group.text">
        <template #activator="{ props: menuProps }">
          <Tooltip location="top" :text="t(group.text)">
            <template #activator="{ props: tooltipProps }">
              <v-btn
                :aria-label="t(group.text)"
                class="table-grid__menu"
                variant="text"
                v-bind="mergeProps(menuProps, tooltipProps ?? {})"
                @mousedown.prevent
              >
                <v-icon :icon="group.icon" size="20" />
                <v-icon icon="mdi-menu-down" size="16" />
              </v-btn>
            </template>
          </Tooltip>
        </template>

        <v-list density="compact" @mousedown.prevent>
          <template v-for="(section, index) in group.sections" :key="index">
            <v-divider v-if="index > 0" class="my-1" />

            <template v-for="item in section" :key="item.text">
              <v-menu v-if="item.options" submenu>
                <template #activator="{ props: submenuProps }">
                  <v-list-item append-icon="mdi-menu-right" :prepend-icon="item.icon" :title="t(item.text)" v-bind="submenuProps" />
                </template>

                <v-list density="compact" @mousedown.prevent>
                  <v-list-item
                    v-for="option in item.options"
                    :key="option.text"
                    :active="option.on"
                    :prepend-icon="option.icon"
                    :title="t(option.text)"
                    @click="option.run"
                  />
                </v-list>
              </v-menu>

              <v-list-item
                v-else
                :active="item.on"
                :disabled="item.disabled"
                :prepend-icon="item.icon"
                :title="t(item.text)"
                @click="item.run"
              />
            </template>
          </template>
        </v-list>
      </v-menu>
    </div>

    <!-- Asked for from a menu, which is gone by then. A table's Undo buttons are gone with it, and a phone has no key for it. -->
    <ConfirmDialog v-model="deleting" :title="t('deleteTable')" @confirm="emit('remove')">
      <template #activator />
      {{ t("deleteTableMessage") }}
    </ConfirmDialog>

    <div class="table-grid__scroll">
      <table class="table-grid__table" :class="{ 'table-grid__table--fit': table.options.fit }">
        <tbody>
          <tr v-for="(row, r) in rows" :key="r" :class="{ 'table-grid__row--line': row.line }">
            <td
              v-for="{ column: c, rows: rowSpan, columns: span } in cellsOf(r)"
              :key="c"
              :class="{ 'table-grid__cell--active': isActive(r, c), 'table-grid__cell--header': (table.header && r === 0) || (table.headerColumn && c === 0) }"
              :colspan="span"
              :rowspan="rowSpan"
              :style="{ textAlign: alignOf(c) }"
              @click="!isActive(r, c) && activate(r, c)"
            >
              <!-- The hidden copy of the text in ::after sizes the field to its content -->
              <div v-if="isActive(r, c)" class="table-grid__field" :data-value="draft">
                <textarea
                  :ref="setField"
                  :aria-label="t('cell', { row: r + 1, column: c + 1 })"
                  class="table-grid__input"
                  enterkeyhint="next"
                  :maxlength="draft.length + Math.max(0, maxLength - latest.length)"
                  rows="1"
                  :value="draft"
                  @beforeinput="onBeforeInput"
                  @blur="onBlur($event, r, c)"
                  @input="onInput"
                  @keydown="onKeydown"
                  @paste="onPaste"
                />
              </div>

              <div
                v-else
                :aria-label="t('cell', { row: r + 1, column: c + 1 })"
                class="table-grid__text"
                role="textbox"
                tabindex="0"
                @focus="activate(r, c)"
              ><FormattedRuns :results="results" :runs="shown?.rows[r]?.cells[c] ?? []" /></div>
            </td>
          </tr>
        </tbody>
      </table>

      <!-- A new element for each batch, so the observer reports at once whether the end is still in view -->
      <div v-if="rows.length < table.rows.length" :key="limit" ref="more" class="table-grid__more" />
    </div>
  </div>
</template>

<script setup lang="ts">
  import type { TextChangeInfo, TextSelection } from "@/utils/textHistory.ts"
  import { useElementSize, useIntersectionObserver, useMediaQuery } from "@vueuse/core"
  import { type ComponentPublicInstance, mergeProps } from "vue"
  import { useSliders } from "@/composables/useSliders.ts"
  import { provideTickBoxes } from "@/composables/useTickBoxes.ts"
  import { addAlert } from "@/services/alert.ts"
  import { isCaretOnEdgeLine } from "@/utils/caret.ts"
  import { addTotals, canHaveHeaderColumn, canHaveLine, columnCount, deleteColumn, deleteRow, type EditTable, emptyTable, escapePipes, insertColumn, insertRow, isEmptyRow, mergeArea, mergeCells, mergesOf, moveColumn, movedColumn, movedRow, moveRow, pasteTable, readTableText, renameColumn, setAlign, setCell, shownCell, splitCell, tableFromText, toggleHeader, toggleHeaderColumn, toggleLine, typedCell, unescapeCell, writeTableText } from "@/utils/tableEdit.ts"
  import { calculateTable, cellText, isCovered, MAX_TABLE_COLUMNS, mergeFinder, readNumber, TABLE_LOOKS, type TableAlign, type TableOptions } from "@/utils/tableFormat.ts"
  import { findTables, parseFormatted, toggleTick } from "@/utils/textFormat.ts"
  import { rebaseSelection } from "@/utils/textRebase.ts"

  interface Tool {
    // The key of its name in the messages
    text: string
    icon: string
    on?: boolean
    disabled?: boolean
    run: () => void
  }

  interface MenuItem extends Omit<Tool, "run"> {
    run?: () => void
    // In a menu of its own
    options?: Tool[]
  }

  // The width of an icon button (small and comfortable), and of the gap between two groups, in pixels
  const BUTTON_WIDTH = 28
  const GAP = 8
  // Rows are rendered in batches, as in NoteTable
  const BATCH_SIZE = 100

  const props = defineProps<{
    // The table's text, from tag to tag
    text: string
    // Between the lines of a note's text: the bar shows only while the table has the focus, and has the table's options
    embedded?: boolean
    // How long the table's text can get
    maxLength: number
    canUndo: boolean
    canRedo: boolean
  }>()

  const emit = defineEmits<{
    "update:text": [text: string, info: TextChangeInfo]
    // The caret went out of the table, before its first row or after its last one
    "leave": [direction: "up" | "down"]
    "edit-text": []
    "remove": []
    "undo": []
    "redo": []
  }>()

  const { t } = useI18n()
  // The text comes back from the parent only with its next render, but adding a row and going to it happen together
  const latest = shallowRef(props.text)
  const table = computed(() => readTableText(latest.value) ?? emptyTable())
  const columns = computed(() => columnCount(table.value))
  const mergeAt = computed(() => mergeFinder(mergesOf(table.value)))
  const shown = computed(() => parseFormatted(latest.value).find(run => run.table)?.table)
  const { values } = useSliders(() => "")
  const results = computed(() => shown.value && calculateTable(shown.value, values.value))

  // #region The cell being edited
  const root = useTemplateRef("root")
  const bar = useTemplateRef("bar")
  const focused = ref(false)
  const active = ref<{ row: number, column: number }>()
  // Where the buttons work: the cell that was edited last
  const place = ref({ row: 0, column: 0 })
  // The same with the rows and columns that it takes, when it is a merged cell
  const cell = computed(() => cellAt(place.value.row, place.value.column))
  // What is typed, with the spaces at its ends that the note's text leaves out
  const draft = ref("")
  // The text of a header's cell when it was entered
  let before = ""
  let field: HTMLTextAreaElement | undefined
  // Before the key that is being typed
  let typedFrom: TextSelection | undefined

  // Going back, the new field is made before the old one is removed, which would clear this
  function setField(element: Element | ComponentPublicInstance | null) {
    if (element) {
      field = element as HTMLTextAreaElement
    }
  }

  const isActive = (row: number, column: number) => active.value?.row === row && active.value.column === column

  // The cell at a place, which can be covered by a merged one
  const cellAt = (row: number, column: number) => mergeAt.value(row, column) ?? { row, column, rows: 1, columns: 1 }

  // The cells of a row that aren't covered
  function cellsOf(row: number) {
    return Array.from({ length: columns.value }, (_, column) => cellAt(row, column)).filter((cell, column) => !isCovered(cell, row, column))
  }

  async function activate(row: number, column: number, caret: TextSelection | "start" | "end" = "end") {
    leave()
    ;({ row, column } = cellAt(Math.min(Math.max(row, 0), table.value.rows.length - 1), Math.min(Math.max(column, 0), columns.value - 1)))
    limit.value = Math.max(limit.value, row + 1)
    active.value = { row, column }
    place.value = { row, column }
    draft.value = before = shownCell(table.value.rows[row]!.cells[column] ?? "")
    await nextTick()
    if (!isActive(row, column)) {
      return
    }

    field?.focus()
    const { start, end } = typeof caret === "string" ? { start: caret === "end" ? draft.value.length : 0, end: caret === "end" ? draft.value.length : 0 } : caret
    field?.setSelectionRange(start, end)
  }

  function leave() {
    const left = active.value
    active.value = undefined
    if (left?.row === 0 && table.value.header) {
      // Calculations name columns by their header, so they follow a new name
      change(renameColumn(table.value, left.column, before), { group: `0:${left.column}` })
    }
  }

  // The field of a cell that was left is removed, which is a blur too
  function onBlur(event: FocusEvent, row: number, column: number) {
    const to = event.relatedTarget
    // The window lost the focus, or the bar or a dialog has it: the cell goes on afterwards, where the link dialog puts its link
    const isPassing = !document.hasFocus() || (to instanceof Element && (bar.value?.contains(to) || to.closest(".v-overlay") !== root.value?.closest(".v-overlay")))
    if (isActive(row, column) && !isPassing) {
      leave()
    }
  }

  function onFocusOut() {
    setTimeout(() => {
      focused.value = active.value !== undefined || (root.value?.contains(document.activeElement) ?? false)
    })
  }

  function onInput(event: Event) {
    const from = typedFrom ?? selection()
    typedFrom = undefined
    draft.value = (event.target as HTMLTextAreaElement).value
    const { row, column } = place.value
    change(setCell(table.value, row, column, typedCell(draft.value)), { from, group: `${row}:${column}` })
  }

  function onKeydown(event: KeyboardEvent) {
    // Keys of a composition, and every key of most Android keyboards (keyCode 229); their Enter arrives as beforeinput
    // eslint-disable-next-line unicorn/prefer-keyboard-event-key -- only keyCode says it is an IME key
    if (event.isComposing || event.keyCode === 229 || event.ctrlKey || event.altKey || event.metaKey) {
      return
    }

    const textarea = event.target as HTMLTextAreaElement
    const { row, column, rows } = cell.value
    const isAt = (position: number) => textarea.selectionStart === position && textarea.selectionEnd === position
    let isHandled = true
    if (event.key === "Enter" && !event.shiftKey) {
      enter()
    } else if (event.key === "Tab") {
      isHandled = tab(event.shiftKey)
    } else if (event.shiftKey) {
      isHandled = false
    } else if (event.key === "ArrowDown" && isCaretOnEdgeLine(textarea, "last")) {
      if (row + rows < table.value.rows.length) {
        void activate(row + rows, column)
      } else {
        emit("leave", "down")
      }
    } else if (event.key === "ArrowUp" && isCaretOnEdgeLine(textarea, "first")) {
      if (row > 0) {
        void activate(row - 1, column)
      } else {
        emit("leave", "up")
      }
    } else if (event.key === "ArrowRight" && isAt(textarea.value.length)) {
      const next = nextCell(1)
      if (next) {
        void activate(next.row, next.column, "start")
      } else {
        emit("leave", "down")
      }
    } else if (event.key === "ArrowLeft" && isAt(0)) {
      const next = nextCell(-1)
      if (next) {
        void activate(next.row, next.column)
      } else {
        emit("leave", "up")
      }
    } else {
      isHandled = false
    }

    if (isHandled) {
      event.preventDefault()
      // The dialog's focus trap listens on the document and ignores defaultPrevented
      event.stopPropagation()
    }
  }

  // The cell after or before this one, row by row, without those that are covered
  function nextCell(by: 1 | -1): { row: number, column: number } | undefined {
    const count = columns.value
    for (let index = place.value.row * count + place.value.column + by; index >= 0 && index < table.value.rows.length * count; index += by) {
      const [row, column] = [Math.floor(index / count), index % count]
      if (!isCovered(mergeAt.value(row, column), row, column)) {
        return { row, column }
      }
    }

    return undefined
  }

  // Phones have no Tab key, so their Enter does the same: with enterkeyhint it is a "next" key
  const isTouch = useMediaQuery("(pointer: coarse)")

  // Down, and into a new row after the last one
  function enter() {
    const { row, column, rows } = cell.value
    if (isTouch.value) {
      tab(false)
    } else if (row + rows < table.value.rows.length) {
      void activate(row + rows, column)
    } else if (!leaveEmptyRow()) {
      addRow(row + rows, column)
    }
  }

  // From a last row that is still empty the way goes on out of the table, without that row, as in a list. Below the header one row always stays.
  function leaveEmptyRow(): boolean {
    const { row } = place.value
    if (row === 0 || row < table.value.rows.length - 1 || !isEmptyRow(table.value.rows[row]!)) {
      return false
    }

    if (row > 1 || !table.value.header) {
      const from = selection()
      active.value = undefined
      change(deleteRow(table.value, row), { from })
    }

    emit("leave", "down")
    return true
  }

  // False when the Tab goes out of the table by itself
  function tab(isBack: boolean): boolean {
    const next = nextCell(isBack ? -1 : 1)
    if (next) {
      void activate(next.row, next.column)
    } else if (isBack) {
      return false
    } else if (!leaveEmptyRow()) {
      addRow(table.value.rows.length, 0)
    }

    return true
  }

  function addRow(row: number, column: number) {
    if (change(insertRow(table.value, row))) {
      void activate(row, column)
    }
  }

  // Enter from keyboards whose keydown didn't say which key it was. A cell is one line.
  function onBeforeInput(event: InputEvent) {
    typedFrom = selection()
    if (event.inputType === "insertParagraph" || event.inputType === "insertLineBreak") {
      event.preventDefault()
      enter()
    }
  }

  // Cells copied from a spreadsheet or a web page, or several lines, go into the cells from this one on
  function onPaste(event: ClipboardEvent) {
    const text = event.clipboardData?.getData("text/plain").replaceAll(/\r\n?/g, "\n").replace(/\n+$/, "") ?? ""
    const pasted = /[\t\n]/.test(text) ? tableFromText(text) : undefined
    if (!pasted) {
      return
    }

    event.preventDefault()
    const { row, column } = place.value
    if (change(pasteTable(table.value, row, column, pasted))) {
      active.value = undefined
      void activate(row, column)
    }
  }
  // #endregion

  // #region Changes
  /**
   * Writes the changed table; false when it would be too long.
   */
  function change(next: EditTable, info?: { from?: TextSelection, group?: string }): boolean {
    return next === table.value || changeText(writeTableText(next), info)
  }

  function changeText(text: string, { from = selection() ?? { start: 0, end: 0 }, group }: { from?: TextSelection, group?: string } = {}): boolean {
    if (text.length > props.maxLength && text.length > latest.value.length) {
      addAlert({ type: "warning", message: t("tooLong") })
      return false
    }

    latest.value = text
    emit("update:text", text, { from, to: selection() ?? from, group })
    return true
  }

  // Another device, Undo or Redo changed the table: the caret stays with the text of its cell
  watch(() => props.text, value => {
    if (value === latest.value) {
      return
    }

    const edited = active.value
    const source = edited && findTables(latest.value)[0]?.source.rows[edited.row]?.cells[edited.column]
    const old = edited && table.value.rows[edited.row]?.cells[edited.column]
    const start = source ? rebaseSelection(latest.value, value, source.start, source.start).start : 0
    latest.value = value
    if (!edited) {
      return
    }

    const at = placeAt(start)
    const next = cellAt(at.row, at.column)
    const text = table.value.rows[next.row]?.cells[next.column] ?? ""
    if (next.row === edited.row && next.column === edited.column) {
      // The one who goes on typing keeps the spaces at the ends
      if (text !== old) {
        draft.value = shownCell(text)
      }
      return
    }

    const isFocused = field !== undefined && document.activeElement === field
    const caret = { start: field?.selectionStart ?? 0, end: field?.selectionEnd ?? 0 }
    active.value = undefined
    if (isFocused) {
      void activate(next.row, next.column, caret)
    }
  })

  provideTickBoxes({
    tickable: computed(() => true),
    tick: place => changeText(toggleTick(latest.value, place))
  })
  // #endregion

  // #region Places in the table's text, for Undo and for the one who puts the caret into the table
  // The cell at a place, or the one after it
  function placeAt(offset: number): { row: number, column: number, start: number } {
    const rows = findTables(latest.value)[0]?.source.rows ?? []
    const row = Math.max(0, rows.findIndex(({ end }) => offset <= end))
    const cells = rows[row]?.cells ?? []
    const column = Math.max(0, cells.findIndex(({ end }) => offset <= end))
    return { row, column, start: cells[column]?.start ?? 0 }
  }

  // How far into the cell's text, as it is shown, a place in the table's text is
  function inCell(offset: number, start: number, row: number, column: number) {
    return Math.min(shownCell(unescapeCell(latest.value.slice(start, Math.max(start, offset)))).length, table.value.rows[row]?.cells[column]?.length ?? 0)
  }

  function select({ start, end }: TextSelection) {
    const { row, column, start: cellStart } = placeAt(start)
    return activate(row, column, { start: inCell(start, cellStart, row, column), end: inCell(end, cellStart, row, column) })
  }

  function selection(): TextSelection | undefined {
    const edited = active.value
    const source = edited && findTables(latest.value)[0]?.source.rows[edited.row]?.cells[edited.column]
    if (!source || !field) {
      return undefined
    }

    const offset = (position: number) => Math.min(source.end, source.start + escapePipes(typedCell(draft.value.slice(0, position))).length)
    return { start: offset(field.selectionStart), end: offset(field.selectionEnd) }
  }

  const focusFirst = () => activate(0, 0)
  const focusLast = (column = columns.value - 1) => activate(table.value.rows.length - 1, column)

  defineExpose({ focusFirst, focusLast, leave, select, selection })
  // #endregion

  // #region Batches
  const more = useTemplateRef("more")
  const limit = ref(BATCH_SIZE)
  const rows = computed(() => table.value.rows.slice(0, limit.value))

  useIntersectionObserver(more, ([entry]) => {
    if (entry?.isIntersecting) {
      limit.value += BATCH_SIZE
    }
  }, { rootMargin: "200px" })
  // #endregion

  // #region Bar
  // Without the padding
  const { width } = useElementSize(bar)
  const alignOf = (column: number) => table.value.aligns[column] ?? "left"

  // Makes the change and goes to a cell, which is another one or has another place afterwards
  function changeAndGo(next: EditTable, row: number, column: number) {
    if (change(next)) {
      active.value = undefined
      void activate(row, column)
    }
  }

  // Makes the change, with the caret where it is
  function changeHere(next: EditTable) {
    change(next)
    if (active.value && document.activeElement !== field) {
      field?.focus()
    }
  }

  const setOptions = (options: Partial<TableOptions>) => changeHere({ ...table.value, options: { ...table.value.options, ...options } })

  // Columns whose cells below the header are all numbers, apart from empty ones
  function summedColumns(): boolean[] {
    const body = shown.value?.rows.slice(table.value.header ? 1 : 0) ?? []
    return Array.from({ length: columns.value }, (_, column) => {
      const texts = body.map(row => cellText(row.cells[column] ?? [], results.value ?? new Map())).filter(text => text !== "")
      return texts.length > 0 && texts.every(text => readNumber(text) !== undefined)
    })
  }

  const historyTools = computed<Tool[]>(() => [
    { text: "undo", icon: "mdi-undo", disabled: !props.canUndo, run: () => emit("undo") },
    { text: "redo", icon: "mdi-redo", disabled: !props.canRedo, run: () => emit("redo") }
  ])

  const rowTools = computed<Tool[]>(() => {
    const { row, column, rows: height } = cell.value
    const { header, rows } = table.value
    const first = header ? 1 : 0
    const [up, down] = [movedRow(table.value, row, -1), movedRow(table.value, row, 1)]
    return [
      { text: "insertAbove", icon: "mdi-table-row-plus-before", disabled: row < first, run: () => changeAndGo(insertRow(table.value, row), row, column) },
      { text: "insertBelow", icon: "mdi-table-row-plus-after", run: () => changeAndGo(insertRow(table.value, row + height), row + height, column) },
      { text: "rowUp", icon: "mdi-arrow-up", disabled: up === undefined, run: () => changeAndGo(moveRow(table.value, row, -1), up!, column) },
      { text: "rowDown", icon: "mdi-arrow-down", disabled: down === undefined, run: () => changeAndGo(moveRow(table.value, row, 1), down!, column) },
      { text: "line", icon: "mdi-border-top-variant", on: rows[row]?.line === true, disabled: !canHaveLine(table.value, row), run: () => changeHere(toggleLine(table.value, row)) },
      { text: "deleteRow", icon: "mdi-table-row-remove", disabled: rows.length < 2, run: () => changeAndGo(deleteRow(table.value, row), row, column) }
    ]
  })

  const columnTools = computed<Tool[]>(() => {
    const { row, column, columns: width } = cell.value
    const first = table.value.headerColumn ? 1 : 0
    const [left, right] = [movedColumn(table.value, column, -1), movedColumn(table.value, column, 1)]
    const isFull = columns.value >= MAX_TABLE_COLUMNS
    return [
      { text: "insertLeft", icon: "mdi-table-column-plus-before", disabled: isFull || column < first, run: () => changeAndGo(insertColumn(table.value, column), row, column) },
      { text: "insertRight", icon: "mdi-table-column-plus-after", disabled: isFull, run: () => changeAndGo(insertColumn(table.value, column + width), row, column + width) },
      { text: "columnLeft", icon: "mdi-arrow-left", disabled: left === undefined, run: () => changeAndGo(moveColumn(table.value, column, -1), row, left!) },
      { text: "columnRight", icon: "mdi-arrow-right", disabled: right === undefined, run: () => changeAndGo(moveColumn(table.value, column, 1), row, right!) },
      ...(["left", "center", "right"] satisfies TableAlign[]).map(align => ({
        text: `align.${align}`,
        icon: `mdi-format-align-${align}`,
        on: alignOf(column) === align,
        run: () => changeHere(setAlign(table.value, column, align))
      })),
      { text: "deleteColumn", icon: "mdi-table-column-remove", disabled: columns.value < 2, run: () => changeAndGo(deleteColumn(table.value, column), row, column) }
    ]
  })

  const cellTools = computed<Tool[]>(() => {
    const { row, column, rows, columns } = cell.value
    const [right, below] = [mergeArea(table.value, row, column, "right"), mergeArea(table.value, row, column, "down")]
    return [
      { text: "mergeRight", icon: "mdi-arrow-expand-right", disabled: !right, run: () => changeAndGo(mergeCells(table.value, right!), row, column) },
      { text: "mergeDown", icon: "mdi-arrow-expand-down", disabled: !below, run: () => changeAndGo(mergeCells(table.value, below!), row, column) },
      { text: "splitCell", icon: "mdi-table-split-cell", disabled: rows * columns === 1, run: () => changeAndGo(splitCell(table.value, { row, column }), row, column) }
    ]
  })

  const tableTools = computed<Tool[]>(() => [
    { text: "header", icon: "mdi-page-layout-header", on: table.value.header, run: () => changeHere(toggleHeader(table.value)) },
    { text: "headerColumn", icon: "mdi-page-layout-sidebar-left", on: table.value.headerColumn, disabled: !canHaveHeaderColumn(table.value), run: () => changeHere(toggleHeaderColumn(table.value)) },
    { text: "totals", icon: "mdi-sigma", run: () => changeHere(addTotals(table.value, summedColumns(), t("total"))) }
  ])

  const deleting = ref(false)
  const lookIcons = { grid: "mdi-grid", rows: "mdi-view-sequential-outline", stripes: "mdi-view-stream" }

  // In sections, with a line between them
  const optionTools = computed<MenuItem[][]>(() => {
    const { look, fit, wrap, sortable } = table.value.options
    return [[
      {
        text: "style",
        icon: "mdi-table-eye",
        options: TABLE_LOOKS.map(name => ({ text: `looks.${name}`, icon: lookIcons[name], on: look === name, run: () => setOptions({ look: name }) }))
      }
    ], [
      { text: "full", icon: "mdi-arrow-expand-horizontal", on: !fit, run: () => setOptions({ fit: !fit }) },
      { text: "wrap", icon: "mdi-wrap", on: wrap, run: () => setOptions({ wrap: !wrap }) },
      { text: "sortable", icon: "mdi-sort", on: sortable, run: () => setOptions({ sortable: !sortable }) }
    ], [
      { text: "editText", icon: "mdi-code-tags", run: () => emit("edit-text") },
      { text: "deleteTable", icon: "mdi-table-remove", run: () => {
        deleting.value = true
      } }
    ]]
  })

  const fits = computed(() => width.value >= (historyTools.value.length + rowTools.value.length + columnTools.value.length + cellTools.value.length + tableTools.value.length + 2) * BUTTON_WIDTH + 5 * GAP)
  // Where the buttons don't all fit, they are in a menu for each group
  const menus = computed<{ text: string, icon: string, sections: MenuItem[][] }[]>(() => [
    ...fits.value
      ? []
      : [
        { text: "row", icon: "mdi-table-row", sections: [rowTools.value] },
        { text: "column", icon: "mdi-table-column", sections: [columnTools.value] },
        { text: "cells", icon: "mdi-table-merge-cells", sections: [cellTools.value] }
      ],
    { text: "options", icon: "mdi-table-cog", sections: [...fits.value ? [] : [tableTools.value], ...props.embedded ? optionTools.value : []] }
  ].filter(menu => menu.sections.length > 0))
  // #endregion
</script>

<style scoped>
  .table-grid__bar {
    align-items: center;
    display: flex;
    margin-inline: -4px;
    min-height: 32px;
  }

  .table-grid__bar--hidden {
    visibility: hidden;
  }

  .table-grid__group {
    display: flex;
    flex: none;
    margin-inline-end: 8px;
  }

  /* As tall as the icon buttons, with room for the arrow */
  .table-grid__menu {
    height: 28px;
    min-width: 0;
    padding: 0 4px;
  }

  .table-grid__scroll {
    overflow-x: auto;
    /* Room for the outline of the cells at the edges */
    padding: 1px;
    scrollbar-width: thin;
  }

  .table-grid__table {
    border-collapse: collapse;
    line-height: 1.5;
    width: 100%;
  }

  .table-grid__table--fit {
    width: auto;
  }

  .table-grid__table td {
    border: thin solid rgba(var(--v-border-color), 0.26);
    cursor: text;
    min-width: 6ch;
    padding: 0;
    vertical-align: top;
  }

  .table-grid__table .table-grid__cell--header {
    background-color: rgba(var(--v-theme-on-surface), 0.06);
    font-weight: 700;
  }

  .table-grid__table .table-grid__row--line td {
    border-top: 2px solid rgba(var(--v-theme-on-surface), 0.5);
  }

  .table-grid__cell--active {
    outline: 2px solid rgb(var(--v-theme-primary));
    outline-offset: -1px;
  }

  .table-grid__text,
  .table-grid__input,
  .table-grid__field::after {
    min-height: calc(1lh + 8px);
    overflow-wrap: anywhere;
    padding: 4px 8px;
    white-space: pre-wrap;
  }

  .table-grid__text,
  .table-grid__field {
    max-width: 40ch;
    width: max-content;
    min-width: 100%;
  }

  .table-grid__text {
    outline: none;
  }

  /* In the grid a click on a link edits its cell; the preview opens it */
  .table-grid__text :deep(a) {
    pointer-events: none;
  }

  .table-grid__field {
    position: relative;
  }

  .table-grid__field::after {
    content: attr(data-value) " ";
    display: block;
    visibility: hidden;
  }

  .table-grid__input {
    background: none;
    border: 0;
    color: inherit;
    font: inherit;
    height: 100%;
    inset: 0;
    letter-spacing: inherit;
    outline: none;
    overflow: hidden;
    position: absolute;
    resize: none;
    text-align: inherit;
    width: 100%;
  }

  .table-grid__more {
    height: 1px;
  }
</style>

<i18n lang="json" locale="en">
{
  "tools": "Table",
  "cell": "Row {row}, column {column}",
  "undo": "Undo",
  "redo": "Redo",
  "row": "Row",
  "insertAbove": "Insert row above",
  "insertBelow": "Insert row below",
  "rowUp": "Move row up",
  "rowDown": "Move row down",
  "line": "Line above the row",
  "deleteRow": "Delete row",
  "column": "Column",
  "insertLeft": "Insert column to the left",
  "insertRight": "Insert column to the right",
  "columnLeft": "Move column left",
  "columnRight": "Move column right",
  "align": {
    "left": "Align left",
    "center": "Align center",
    "right": "Align right"
  },
  "deleteColumn": "Delete column",
  "cells": "Merge cells",
  "mergeRight": "Merge with the cell to the right",
  "mergeDown": "Merge with the cell below",
  "splitCell": "Split cell",
  "options": "Table options",
  "header": "Header row",
  "headerColumn": "Header column",
  "totals": "Add a row of totals",
  "total": "Total",
  "style": "Style",
  "looks": {
    "grid": "Grid",
    "rows": "Rows",
    "stripes": "Stripes"
  },
  "full": "Full width",
  "wrap": "Wrap long texts",
  "sortable": "Sort by the header",
  "editText": "Edit as text",
  "deleteTable": "Delete table",
  "deleteTableMessage": "Delete this table with everything in it?",
  "tooLong": "The text would be too long with this change."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "tools": "Táblázat",
  "cell": "{row}. sor, {column}. oszlop",
  "undo": "Visszavonás",
  "redo": "Mégis",
  "row": "Sor",
  "insertAbove": "Sor beszúrása fölé",
  "insertBelow": "Sor beszúrása alá",
  "rowUp": "Sor feljebb",
  "rowDown": "Sor lejjebb",
  "line": "Vonal a sor fölött",
  "deleteRow": "Sor törlése",
  "column": "Oszlop",
  "insertLeft": "Oszlop beszúrása balra",
  "insertRight": "Oszlop beszúrása jobbra",
  "columnLeft": "Oszlop balra",
  "columnRight": "Oszlop jobbra",
  "align": {
    "left": "Balra igazítás",
    "center": "Középre igazítás",
    "right": "Jobbra igazítás"
  },
  "deleteColumn": "Oszlop törlése",
  "cells": "Cellák egyesítése",
  "mergeRight": "Egyesítés a jobbra lévő cellával",
  "mergeDown": "Egyesítés az alatta lévő cellával",
  "splitCell": "Cella felosztása",
  "options": "Táblázat beállításai",
  "header": "Fejlécsor",
  "headerColumn": "Fejlécoszlop",
  "totals": "Összegző sor hozzáadása",
  "total": "Összesen",
  "style": "Stílus",
  "looks": {
    "grid": "Rács",
    "rows": "Sorok",
    "stripes": "Csíkok"
  },
  "full": "Teljes szélesség",
  "wrap": "Hosszú szövegek tördelése",
  "sortable": "Rendezés a fejléccel",
  "editText": "Szerkesztés szövegként",
  "deleteTable": "Táblázat törlése",
  "deleteTableMessage": "Törli ezt a táblázatot mindennel, ami benne van?",
  "tooLong": "Ezzel a módosítással túl hosszú lenne a szöveg."
}
</i18n>
