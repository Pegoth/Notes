<template>
  <!-- On lines of its own, like a code block: the line breaks around it stay in the text -->
  <span class="note-table" :class="[`note-table--${table.look}`, { 'note-table--fit': table.fit, 'note-table--wrap': table.wrap }]">
    <table class="note-table__table">
      <thead v-if="table.header">
        <tr>
          <th
            v-for="{ cell, column, columns: span } in cellsOf(0)"
            :key="column"
            :aria-sort="ariaSort(column)"
            :class="[classOf(0, column, span), { 'note-table__cell--sortable': table.sortable }]"
            :colspan="span"
            scope="col"
            :style="styleOf(0, column)"
            @click="onHeaderClick($event, column)"
          >
            <span class="note-table__header" :class="{ 'note-table__header--right': table.aligns[column] === 'right' }">
              <span v-if="isPlain(cell)" v-text="cell[0]?.text" />
              <span v-else><FormattedRuns :results="results" :runs="cell" /></span>

              <!-- Beside the text, which may hold links and tick boxes; a click on the text sorts too -->
              <button v-if="table.sortable" :aria-label="t('sort', { column: nameOf(column) })" class="note-table__sort" type="button">
                <v-icon :class="{ 'note-table__unsorted': sort?.column !== column }" :icon="iconOf(column)" />
              </button>
            </span>
          </th>
        </tr>
      </thead>

      <tbody>
        <tr v-for="{ index, line, stripe } in rows" :key="index" :class="{ 'note-table__row--line': line, 'note-table__row--stripe': stripe }">
          <component
            :is="isRowHeader(column) ? 'th' : 'td'"
            v-for="{ cell, column, rows: rowSpan, columns: span } in cellsOf(index)"
            :key="column"
            :class="classOf(index, column, span)"
            :colspan="span"
            :rowspan="rowSpan"
            :scope="isRowHeader(column) ? 'row' : undefined"
            :style="styleOf(index, column)"
          >
            <template v-if="isPlain(cell)">{{ cell[0]?.text }}</template>
            <FormattedRuns v-else :results="results" :runs="cell" />
          </component>
        </tr>
      </tbody>
    </table>

    <!-- A new element for each batch, so the observer reports at once whether the end is still in view -->
    <span v-if="rows.length < order.length" :key="limit" ref="more" class="note-table__more" />
  </span>
</template>

<script setup lang="ts">
  import type { FormatRun } from "@/utils/textFormat.ts"
  import { useIntersectionObserver } from "@vueuse/core"
  import { useHighlight } from "@/composables/useHighlight.ts"
  import { useSliders } from "@/composables/useSliders.ts"
  import { calculateTable, cellText, type FormatTable, isCovered, mergeFinder, orderRows, type TableOrder, type TableSort } from "@/utils/tableFormat.ts"

  const props = defineProps<{ table: FormatTable }>()

  // Rows are rendered in batches, as in ChecklistPreview
  const BATCH_SIZE = 100
  // Cells with up to this many characters stay on one line. In the others words of up to LONGEST_WORD characters aren't broken: a table that can't get narrower scrolls.
  const SHORT = 10
  const LONGEST_WORD = 20
  const EMPTY: readonly FormatRun[] = []

  const { t, locale } = useI18n()
  const { values } = useSliders(() => "")
  const highlight = useHighlight()
  const results = computed(() => calculateTable(props.table, values.value))
  const columns = computed(() => props.table.rows.reduce((most, row) => Math.max(most, row.cells.length), 0))

  const mergeAt = computed(() => mergeFinder(props.table.merges))

  // A place that is covered has the cell that covers it
  function cellOf(row: number, column: number) {
    const place = mergeAt.value(row, column) ?? { row, column }
    return props.table.rows[place.row]?.cells[place.column] ?? EMPTY
  }

  // The cells to draw in a row, with the rows and columns that a merged one takes
  function cellsOf(row: number) {
    const count = row === 0 && props.table.header ? props.table.rows[0]!.cells.length : columns.value
    return Array.from({ length: count }, (_, column) => ({ column, cell: cellOf(row, column), merge: mergeAt.value(row, column) }))
      .filter(({ column, merge }) => !isCovered(merge, row, column))
      .map(({ column, cell, merge }) => ({ column, cell, rows: merge?.rows, columns: merge?.columns }))
  }

  const isRowHeader = (column: number) => props.table.headerColumn === true && column === 0

  // Most cells are plain text, which needs no component of its own
  function isPlain(cell: readonly FormatRun[]) {
    return highlight.value.length === 0 && (cell.length === 0 || (cell.length === 1 && Object.keys(cell[0]!).length === 1))
  }

  // #region Sorting: only what this device shows, never the note
  const sort = ref<TableSort>()
  const sorted = shallowRef<TableOrder[]>()

  // What the rows are sorted by, without the state of the tick boxes: a row stays in its place when it is ticked, until the header is clicked again
  const content = computed(() => sort.value && props.table.rows.map((_, row) => cellText(cellOf(row, sort.value!.column), results.value).replaceAll("[x]", "[ ]")).join("\n"))
  const shape = computed(() => [props.table.rows.map(row => row.line ? 1 : 0).join(""), ...props.table.merges?.map(({ row, rows }) => `${row}+${rows}`) ?? []].join(" "))
  watch([sort, content, locale, shape], () => {
    sorted.value = sort.value && orderRows(props.table, results.value, sort.value, locale.value)
  })

  const order = computed(() => (props.table.sortable && props.table.header && sorted.value) || orderRows(props.table))

  // Up, down, and back to as typed
  function sortBy(column: number) {
    sort.value = sort.value?.column === column ? (sort.value.down ? undefined : { column, down: true }) : { column, down: false }
  }

  function onHeaderClick(event: MouseEvent, column: number) {
    if (!props.table.sortable || (event.target as Element).closest("a")) {
      return
    }

    // On a card the click would open the note, and on a checklist entry tick it
    event.stopPropagation()
    // One that ends a text selection is for copying
    if (!globalThis.getSelection()?.toString()) {
      sortBy(column)
    }
  }

  function ariaSort(column: number) {
    return props.table.sortable && sort.value?.column === column ? (sort.value.down ? "descending" : "ascending") : undefined
  }

  function iconOf(column: number) {
    return sort.value?.column === column ? (sort.value.down ? "mdi-arrow-down" : "mdi-arrow-up") : "mdi-unfold-more-horizontal"
  }

  const nameOf = (column: number) => cellText(cellOf(0, column), results.value) || String(column + 1)
  // #endregion

  // #region Batches
  const more = useTemplateRef("more")
  const limit = ref(BATCH_SIZE)
  // Rows that a merged cell joins are one stripe
  const rows = computed(() => {
    let stripe = true
    return order.value.slice(0, limit.value).map(row => {
      stripe = row.joined ? stripe : !stripe
      return { ...row, stripe }
    })
  })

  useIntersectionObserver(more, ([entry]) => {
    if (entry?.isIntersecting) {
      limit.value += BATCH_SIZE
    }
  }, { rootMargin: "200px" })
  // #endregion

  // #region Looks
  function isShort(row: number, column: number) {
    return !props.table.wrap || cellText(cellOf(row, column), results.value).length <= SHORT
  }

  function classOf(row: number, column: number, span = 1) {
    return {
      "note-table__cell--short": isShort(row, column),
      "note-table__cell--first": column === 0,
      "note-table__cell--last": column + span >= columns.value,
      "note-table__cell--side": isRowHeader(column) && span === 1
    }
  }

  function styleOf(row: number, column: number) {
    const align = props.table.aligns[column]
    const word = isShort(row, column) ? 0 : Math.max(...cellText(cellOf(row, column), results.value).split(/\s+/).map(part => part.length))
    return {
      textAlign: align === "left" ? undefined : align,
      // With the padding and the line, and the arrow in a header
      minWidth: word === 0 ? undefined : `calc(${Math.min(word, LONGEST_WORD)}ch + ${row === 0 && props.table.header && props.table.sortable ? "1.25em + " : ""}17px)`
    }
  }
  // #endregion
</script>

<style scoped>
  /* As wide as the text, or as its cells with "fit": a wider table scrolls by itself, not the note */
  .note-table {
    display: inline-block;
    margin-block: 2px;
    max-width: 100%;
    overflow-x: auto;
    scrollbar-width: thin;
    vertical-align: top;
    white-space: normal;
    width: 100%;
  }

  .note-table__table {
    border-collapse: collapse;
    line-height: 1.5;
    width: 100%;
  }

  .note-table--fit,
  .note-table--fit .note-table__table {
    width: auto;
  }

  .note-table__table :is(th, td) {
    /* At least one line: a row may have only empty cells */
    height: calc(1.5em + 4px);
    overflow-wrap: anywhere;
    padding: 2px 8px;
    text-align: start;
    vertical-align: top;
    white-space: pre-wrap;
  }

  .note-table__table .note-table__cell--short {
    white-space: pre;
  }

  .note-table__table th {
    font-weight: 700;
  }

  .note-table__table thead th {
    vertical-align: bottom;
  }

  .note-table__more {
    display: block;
    height: 1px;
  }

  /* Below the header, and where a line across was typed: as grey as the app's separators */
  .note-table__table thead tr {
    border-bottom: thin solid rgba(var(--v-theme-on-surface), 0.38);
  }

  .note-table--rows tbody tr + tr {
    border-top: thin solid rgba(var(--v-border-color), var(--v-border-opacity));
  }

  .note-table__table tbody .note-table__row--line {
    border-top: 2px solid rgba(var(--v-theme-on-surface), 0.5);
  }

  .note-table--grid :is(th, td) {
    border: thin solid rgba(var(--v-border-color), 0.26);
  }

  .note-table--grid th {
    background-color: rgba(var(--v-theme-on-surface), 0.06);
  }

  .note-table--grid .note-table__row--line :is(th, td) {
    border-top: 2px solid rgba(var(--v-theme-on-surface), 0.5);
  }

  /* After the header column, as below the header */
  .note-table__table .note-table__cell--side {
    border-inline-end: thin solid rgba(var(--v-theme-on-surface), 0.38);
  }

  /* Without lines at the sides the text starts where the note's text does */
  .note-table--rows .note-table__cell--first {
    padding-inline-start: 0;
  }

  .note-table--rows .note-table__cell--last {
    padding-inline-end: 0;
  }

  .note-table--stripes .note-table__row--stripe {
    background-color: rgba(var(--v-theme-on-surface), 0.06);
  }

  .note-table__cell--sortable {
    cursor: pointer;
  }

  .note-table__header {
    display: inline-flex;
    gap: 0.25em;
  }

  /* The text stays above the numbers */
  .note-table__header--right {
    flex-direction: row-reverse;
  }

  .note-table__sort {
    background: none;
    border: 0;
    color: inherit;
    cursor: pointer;
    font: inherit;
    padding: 0;
  }

  .note-table__sort > :deep(.v-icon) {
    font-size: 1em;
  }

  .note-table__sort:focus-visible {
    outline: 2px solid currentcolor;
  }

  .note-table__unsorted {
    opacity: 0.45;
  }
</style>

<i18n lang="json" locale="en">
{
  "sort": "Sort by {column}"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "sort": "Rendezés: {column}"
}
</i18n>
