<template>
  <v-dialog
    v-model="visible"
    :fullscreen="xs"
    max-width="100%"
    scrollable
    width="800px"
  >
    <v-card prepend-icon="mdi-table" :title="existing ? t('titleEdit') : t('title')">
      <template #append>
        <Tooltip location="bottom" :text="t('close')">
          <template #activator="{ props: tooltipProps }">
            <v-btn
              :aria-label="t('close')"
              density="comfortable"
              icon="mdi-close"
              variant="text"
              v-bind="tooltipProps"
              @click="visible = false"
            />
          </template>
        </Tooltip>
      </template>

      <v-card-text :key="formKey" @keydown.capture="onKeydown">
        <TableGrid
          ref="grid"
          :can-redo="history.canRedo.value"
          :can-undo="history.canUndo.value"
          :max-length="maxLength"
          :text="text"
          @redo="step('redo')"
          @undo="step('undo')"
          @update:text="change"
        />

        <div class="d-flex flex-wrap align-center ga-4 mt-4">
          <v-btn-toggle
            :aria-label="t('look')"
            color="primary"
            density="compact"
            mandatory
            :model-value="options.look"
            variant="outlined"
            @update:model-value="setOptions({ look: $event })"
          >
            <v-btn
              v-for="look in TABLE_LOOKS"
              :key="look"
              size="small"
              :text="t(`looks.${look}`)"
              :value="look"
            />
          </v-btn-toggle>

          <v-checkbox-btn class="flex-0-0" :label="t('full')" :model-value="!options.fit" @update:model-value="setOptions({ fit: $event !== true })" />
          <v-checkbox-btn class="flex-0-0" :label="t('wrap')" :model-value="options.wrap" @update:model-value="setOptions({ wrap: $event === true })" />
          <v-checkbox-btn class="flex-0-0" :label="t('sortable')" :model-value="options.sortable" @update:model-value="setOptions({ sortable: $event === true })" />
        </div>

        <div class="text-title-small mt-4">{{ t("preview") }}</div>
        <div class="table-dialog__preview mt-2"><FormattedText :text="text" /></div>
      </v-card-text>

      <v-divider />

      <v-card-actions>
        <ConfirmDialog v-if="existing" :title="t('remove')" @confirm="remove">
          <template #activator="{ props: confirmProps }">
            <v-btn color="error" :text="t('remove')" variant="plain" v-bind="confirmProps" />
          </template>

          {{ t("removeMessage") }}
        </ConfirmDialog>

        <v-spacer />
        <v-btn :text="t('cancel')" variant="plain" @click="visible = false" />
        <v-btn color="primary" :text="existing ? t('save') : t('insert')" variant="tonal" @click="save" />
      </v-card-actions>
    </v-card>
  </v-dialog>
</template>

<script setup lang="ts">
  import { useDisplay } from "vuetify/framework"
  import { type EditTable, emptyTable, readTableText, writeTableText } from "@/utils/tableEdit.ts"
  import { TABLE_LOOKS, type TableOptions } from "@/utils/tableFormat.ts"
  import { createTextHistory, historyKey, type TextChangeInfo } from "@/utils/textHistory.ts"

  const visible = defineModel<boolean>({ required: true })

  const props = defineProps<{
    // The table that is edited, instead of a new one
    existing: boolean
    // What it starts from: the table's text, from tag to tag, or that of the selected lines
    initial: string
    maxLength: number
  }>()

  const emit = defineEmits<{
    save: [text: string]
    remove: []
  }>()

  const { t } = useI18n()
  const { xs } = useDisplay()
  const history = createTextHistory()
  const grid = useTemplateRef("grid")
  const formKey = ref(0)
  const text = ref("")

  // Start afresh every time, in the first cell
  watch(visible, async isVisible => {
    if (!isVisible) {
      return
    }

    text.value = props.initial
    history.clear()
    formKey.value++
    await nextTick()
    void grid.value?.focusFirst()
  })

  const table = computed<EditTable>(() => readTableText(text.value) ?? emptyTable())
  const options = computed(() => table.value.options)

  function setOptions(options: Partial<TableOptions>) {
    const caret = { start: 0, end: 0 }
    change(writeTableText({ ...table.value, options: { ...table.value.options, ...options } }), { from: caret, to: caret })
  }

  function change(next: string, { from, to, group }: TextChangeInfo) {
    history.record(text.value, next, from, to, group)
    text.value = next
  }

  async function step(direction: "undo" | "redo") {
    const result = history[direction](text.value)
    if (result) {
      text.value = result.text
      await nextTick()
      void grid.value?.select(result.selection)
    }
  }

  // Undo in a field would only know its own cell
  function onKeydown(event: KeyboardEvent) {
    const direction = historyKey(event)
    if (direction) {
      event.preventDefault()
      event.stopPropagation()
      void step(direction)
    }
  }

  function save() {
    emit("save", text.value)
    visible.value = false
  }

  function remove() {
    emit("remove")
    visible.value = false
  }
</script>

<style scoped>
  .table-dialog__preview {
    overflow-wrap: anywhere;
    white-space: pre-wrap;
  }
</style>

<i18n lang="json" locale="en">
{
  "title": "New table",
  "titleEdit": "Edit table",
  "look": "Look",
  "looks": {
    "grid": "Grid",
    "rows": "Rows",
    "stripes": "Stripes"
  },
  "full": "Full width",
  "wrap": "Wrap long texts",
  "sortable": "Sort by the header",
  "preview": "Preview",
  "insert": "Insert",
  "remove": "Delete table",
  "removeMessage": "Delete this table with everything in it?"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Új táblázat",
  "titleEdit": "Táblázat szerkesztése",
  "look": "Megjelenés",
  "looks": {
    "grid": "Rács",
    "rows": "Sorok",
    "stripes": "Csíkok"
  },
  "full": "Teljes szélesség",
  "wrap": "Hosszú szövegek tördelése",
  "sortable": "Rendezés a fejléccel",
  "preview": "Előnézet",
  "insert": "Beszúrás",
  "remove": "Táblázat törlése",
  "removeMessage": "Törli ezt a táblázatot mindennel, ami benne van?"
}
</i18n>
