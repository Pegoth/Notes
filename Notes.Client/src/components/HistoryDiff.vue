<template>
  <div class="history-diff">
    <template v-for="(part, partIndex) in folded" :key="partIndex">
      <template v-if="part.type === 'Text'">
        <template v-for="(line, lineIndex) in part.rows" :key="lineIndex">
          <button
            v-if="line.kind === 'gap'"
            class="history-diff__gap text-medium-emphasis"
            type="button"
            @click="open(partIndex, line)"
          >
            {{ t("unchangedLines", line.rows.length) }}
          </button>

          <!-- An empty line still takes its height -->
          <div v-else class="history-diff__line note-text" :class="`history-diff--${line.kind}`"><template v-if="line.segments"><span
                                                                                                   v-for="(segment, segmentIndex) in line.segments"
                                                                                                   :key="segmentIndex"
                                                                                                   :class="`history-diff__word--${segment.kind}`"
                                                                                                 >{{ segment.text }}</span></template>

            <template v-else>{{ line.text || "\u200B" }}</template></div>
        </template>
      </template>

      <template v-else>
        <template v-for="(entry, entryIndex) in part.rows" :key="entryIndex">
          <button
            v-if="entry.kind === 'gap'"
            class="history-diff__gap text-medium-emphasis"
            type="button"
            @click="open(partIndex, entry)"
          >
            {{ t("unchangedEntries", entry.rows.length) }}
          </button>

          <div
            v-else
            class="history-diff__entry d-flex align-start"
            :class="`history-diff--${entry.kind}`"
            :style="{ paddingInlineStart: `${entry.depth * 20}px` }"
          >
            <v-icon
              :aria-label="entry.tick ? t(entry.tick) : entry.checked ? t('checked') : t('unchecked')"
              class="history-diff__box"
              :class="{ 'history-diff__box--changed': entry.tick }"
              :icon="entry.checked ? 'mdi-checkbox-marked-outline' : 'mdi-checkbox-blank-outline'"
              size="small"
            />

            <span class="history-diff__text note-text" :class="{ 'text-decoration-line-through': entry.checked }"><template v-if="entry.segments"><span
                                                                                                                    v-for="(segment, segmentIndex) in entry.segments"
                                                                                                                    :key="segmentIndex"
                                                                                                                    :class="`history-diff__word--${segment.kind}`"
                                                                                                                  >{{ segment.text }}</span></template>

              <template v-else>{{ entry.text || "\u200B" }}</template></span>

            <v-icon
              v-if="entry.moved"
              :aria-label="t('moved')"
              class="history-diff__moved"
              icon="mdi-swap-vertical"
              size="small"
            />
          </div>
        </template>
      </template>
    </template>
  </div>
</template>

<script setup lang="ts">
  import { type ChecklistRow, type DiffPart, foldUnchanged, type Gap, type TextLine } from "@/utils/noteDiff.ts"

  type FoldedPart = { type: "Text", rows: (TextLine | Gap<TextLine>)[] } | { type: "Checklist", rows: (ChecklistRow | Gap<ChecklistRow>)[] }

  const props = defineProps<{
    parts: DiffPart[]
    // Leaves out long runs of unchanged rows, which a click shows
    fold?: boolean
  }>()

  const { t } = useI18n()

  // The opened gaps, as "<part>:<index of the gap's first row>"; reset when the diff changes
  const opened = ref(new Set<string>())
  watch(() => props.parts, () => opened.value = new Set())

  function rowsOf(part: DiffPart): readonly unknown[] {
    return part.type === "Text" ? part.lines : part.rows
  }

  function foldRows<T extends TextLine | ChecklistRow>(rows: T[], partIndex: number): (T | Gap<T>)[] {
    if (!props.fold) {
      return rows
    }

    // An opened gap shows its rows in place
    return foldUnchanged(rows, 2).flatMap(row => row.kind === "gap" && opened.value.has(`${partIndex}:${rows.indexOf((row as Gap<T>).rows[0]!)}`) ? (row as Gap<T>).rows : [row])
  }

  const folded = computed<FoldedPart[]>(() => props.parts.map((part, partIndex) => part.type === "Text"
    ? { type: "Text", rows: foldRows(part.lines, partIndex) }
    : { type: "Checklist", rows: foldRows(part.rows, partIndex) }))

  function open(partIndex: number, gap: Gap<TextLine> | Gap<ChecklistRow>) {
    opened.value = new Set([...opened.value, `${partIndex}:${rowsOf(props.parts[partIndex]!).indexOf(gap.rows[0])}`])
  }
</script>

<style scoped>
  .history-diff__line,
  .history-diff__text {
    overflow-wrap: anywhere;
    white-space: pre-wrap;
  }

  .history-diff__line,
  .history-diff__entry {
    padding-inline-end: 4px;
  }

  .history-diff--added {
    background-color: rgba(var(--v-theme-success), 0.16);
  }

  .history-diff--removed {
    background-color: rgba(var(--v-theme-error), 0.16);
    text-decoration: line-through;
  }

  .history-diff--same {
    color: rgba(var(--v-theme-on-surface), var(--v-medium-emphasis-opacity));
  }

  .history-diff__word--added {
    background-color: rgba(var(--v-theme-success), 0.32);
  }

  .history-diff__word--removed {
    background-color: rgba(var(--v-theme-error), 0.32);
    text-decoration: line-through;
  }

  .history-diff__box {
    flex: none;
    margin-block-start: 1px;
    margin-inline-end: 4px;
  }

  .history-diff__box--changed,
  .history-diff__moved {
    color: rgb(var(--v-theme-info));
  }

  .history-diff__text {
    flex: 1 1 auto;
    min-width: 0;
  }

  .history-diff__moved {
    flex: none;
    margin-inline-start: 4px;
  }

  .history-diff__gap {
    background: none;
    border: none;
    display: block;
    font-style: italic;
    padding: 2px 0;
    text-align: start;
    width: 100%;
  }

  .history-diff__gap:hover {
    text-decoration: underline;
  }
</style>

<i18n lang="json" locale="en">
{
  "unchangedLines": "1 unchanged line | {n} unchanged lines",
  "unchangedEntries": "1 unchanged entry | {n} unchanged entries",
  "checked": "Ticked",
  "unchecked": "Not ticked",
  "ticked": "Ticked in this change",
  "unticked": "Unticked in this change",
  "moved": "Moved"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "unchangedLines": "1 változatlan sor | {n} változatlan sor",
  "unchangedEntries": "1 változatlan elem | {n} változatlan elem",
  "checked": "Kipipálva",
  "unchecked": "Nincs kipipálva",
  "ticked": "Ebben a változásban kipipálva",
  "unticked": "Ebben a változásban a pipa levéve",
  "moved": "Áthelyezve"
}
</i18n>
