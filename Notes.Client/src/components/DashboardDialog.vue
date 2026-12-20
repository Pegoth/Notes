<template>
  <v-dialog v-model="visible" max-width="100%" width="500px">
    <v-card :prepend-icon="dashboard ? 'mdi-view-dashboard-edit-outline' : 'mdi-view-dashboard-outline'" :title="dashboard ? t('editTitle') : t('addTitle')">
      <v-form :key="formKey" @submit.prevent="save">
        <v-card-text class="d-flex flex-column ga-2">
          <v-text-field
            v-model="name"
            autofocus
            :counter="MAX_GROUP_NAME_LENGTH"
            :label="t('name')"
            prepend-inner-icon="mdi-view-dashboard-outline"
            :rules="rules"
          />

          <!-- How many one-cell notes fit across the page and in its visible height -->
          <v-row density="compact">
            <v-col cols="12" sm="6">
              <v-number-input
                v-model="columns"
                :label="t('columns')"
                :max="MAX_DASHBOARD_SIZE"
                :min="1"
                prepend-inner-icon="mdi-arrow-expand-horizontal"
              />
            </v-col>

            <v-col cols="12" sm="6">
              <v-number-input
                v-model="rows"
                :label="t('rows')"
                :max="MAX_DASHBOARD_SIZE"
                :min="1"
                prepend-inner-icon="mdi-arrow-expand-vertical"
              />
            </v-col>
          </v-row>

          <div class="text-body-small text-medium-emphasis">{{ t("sizeHint") }}</div>
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <v-spacer />
          <v-btn :text="t('cancel')" variant="plain" @click="visible = false" />
          <v-btn color="primary" :text="t('save')" type="submit" variant="tonal" />
        </v-card-actions>
      </v-form>
    </v-card>
  </v-dialog>
</template>

<script setup lang="ts">
  import type { DashboardRecord } from "@/db/database.ts"
  import type { SubmitEventPromise } from "vuetify"
  import { clampSize, DEFAULT_COLUMNS, DEFAULT_ROWS, type GridSize, MAX_DASHBOARD_SIZE } from "@/utils/dashboardLayout.ts"
  import { MAX_GROUP_NAME_LENGTH } from "@/utils/noteContent.ts"

  const visible = defineModel<boolean>({ required: true })

  const props = defineProps<{
    // The dashboard being edited; undefined adds one
    dashboard?: DashboardRecord
  }>()

  const emits = defineEmits<{
    (e: "save", values: GridSize & { name: string }): void
  }>()

  const { t } = useI18n()
  const formKey = ref(0)
  const name = ref("")
  const columns = ref<number | null>(DEFAULT_COLUMNS)
  const rows = ref<number | null>(DEFAULT_ROWS)

  // The server's rules, as for a group name: 1 to 100 characters, not blank, without control characters
  const rules = [
    (value: string) => !!value.trim() || t("required", { field: t("name") }),
    (value: string) => (value.trim().length <= MAX_GROUP_NAME_LENGTH && !/\p{Cc}/u.test(value)) || t("format", { max: MAX_GROUP_NAME_LENGTH })
  ]

  // Start from the current values every time
  watch(visible, isVisible => {
    if (isVisible) {
      name.value = props.dashboard?.name ?? ""
      columns.value = props.dashboard?.columns ?? DEFAULT_COLUMNS
      rows.value = props.dashboard?.rows ?? DEFAULT_ROWS
      formKey.value++
    }
  })

  async function save(event: SubmitEventPromise) {
    if (!(await event).valid) return

    // An emptied or out-of-range size is taken back into 1–12
    emits("save", {
      name: name.value.trim(),
      columns: clampSize(columns.value ?? props.dashboard?.columns ?? DEFAULT_COLUMNS),
      rows: clampSize(rows.value ?? props.dashboard?.rows ?? DEFAULT_ROWS)
    })
    visible.value = false
  }
</script>

<i18n lang="json" locale="en">
{
  "addTitle": "New dashboard",
  "editTitle": "Edit dashboard",
  "name": "Name",
  "columns": "Columns",
  "rows": "Rows",
  "sizeHint": "How many notes fit across the page and in its height, 1 to 12 each. A note can take more cells, and the page scrolls further down. Changing the size scales the layout.",
  "format": "The name can be at most {max} characters long and can't contain control characters."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "addTitle": "Új irányítópult",
  "editTitle": "Irányítópult szerkesztése",
  "name": "Név",
  "columns": "Oszlopok",
  "rows": "Sorok",
  "sizeHint": "Hány jegyzet fér el egymás mellett és a képernyő magasságában, mindkettő 1 és 12 között. Egy jegyzet több cellát is elfoglalhat, és az oldal lejjebb is görgethető. A méret módosítása arányosan átméretezi az elrendezést.",
  "format": "A név legfeljebb {max} karakter hosszú lehet, és nem tartalmazhat vezérlőkaraktereket."
}
</i18n>
