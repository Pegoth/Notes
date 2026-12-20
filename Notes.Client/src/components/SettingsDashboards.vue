<template>
  <v-card
    id="dashboards"
    class="settings-dashboards"
    prepend-icon="mdi-view-dashboard-outline"
    :subtitle="t('subtitle')"
    :title="t('title')"
  >
    <v-list>
      <!-- Dragged by the handle; the new neighbours give the dashboard its new key -->
      <VueDraggable
        v-model="list"
        :animation="150"
        handle=".settings-dashboards__handle"
        @end="onEnd"
        @start="onStart"
        @update="onUpdate"
      >
        <v-list-item
          v-for="dashboard in list"
          :key="dashboard.id"
          :subtitle="subtitleOf(dashboard)"
          :title="dashboard.name"
        >
          <template #prepend>
            <div :aria-label="t('move')" class="settings-dashboards__handle d-flex align-center justify-center me-2" role="button">
              <v-icon icon="mdi-drag-vertical" />
            </div>

            <v-icon icon="mdi-view-dashboard-outline" />
          </template>

          <template #append>
            <Tooltip location="left" :text="t('edit')">
              <template #activator="{ props: tooltipProps }">
                <v-btn
                  :aria-label="t('edit')"
                  class="settings-dashboards__button"
                  icon="mdi-pencil-outline"
                  variant="text"
                  v-bind="tooltipProps"
                  @click="startEdit(dashboard)"
                />
              </template>
            </Tooltip>

            <ConfirmDialog :title="t('deleteTitle')" @confirm="notesStore.deleteDashboard(dashboard.id)">
              <template #activator="{ props: confirmProps }">
                <Tooltip location="left" :text="t('delete')">
                  <template #activator="{ props: tooltipProps }">
                    <v-btn
                      :aria-label="t('delete')"
                      class="settings-dashboards__button"
                      color="error"
                      icon="mdi-delete-outline"
                      variant="text"
                      v-bind="mergeProps(confirmProps, tooltipProps ?? {})"
                    />
                  </template>
                </Tooltip>
              </template>

              {{ t("deleteMessage", { name: dashboard.name }) }}
            </ConfirmDialog>
          </template>
        </v-list-item>
      </VueDraggable>

      <v-list-item v-if="notesStore.liveDashboards.length === 0" disabled :title="t('empty')" />
    </v-list>

    <v-divider />

    <v-card-actions>
      <v-spacer />

      <v-btn
        color="primary"
        prepend-icon="mdi-view-dashboard-outline"
        :text="t('add')"
        variant="tonal"
        @click="startAdd"
      />
    </v-card-actions>

    <DashboardDialog v-model="dialogVisible" :dashboard="editing" @save="save" />
  </v-card>
</template>

<script setup lang="ts">
  import type { DashboardRecord } from "@/db/database.ts"
  import type { GridSize } from "@/utils/dashboardLayout.ts"
  import { mergeProps } from "vue"
  import { type DraggableEvent, VueDraggable } from "vue-draggable-plus"
  import { useAppStore } from "@/stores/app.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { keyForDrop } from "@/sync/keys.ts"
  import { scaleItems } from "@/utils/dashboardLayout.ts"

  const { t } = useI18n()
  const appStore = useAppStore()
  const notesStore = useNotesStore()
  const dialogVisible = ref(false)
  // The dashboard being edited; undefined while adding one
  const editing = ref<DashboardRecord>()
  // The displayed order. The drag library reorders it on drop, before the new key reaches the database.
  const list = ref<DashboardRecord[]>([])
  let dragging = false
  // The dashboards changed during a drag
  let stale = false

  // Changes that arrive during a drag wait for the drop, so the list doesn't change under the dragged row
  watch(() => notesStore.liveDashboards, dashboards => {
    if (dragging) {
      stale = true
    } else {
      list.value = dashboards
    }
  }, { immediate: true })

  function subtitleOf(dashboard: DashboardRecord) {
    const size = `${dashboard.columns} × ${dashboard.rows}`
    return dashboard.id === notesStore.currentDashboard?.id ? `${size} · ${t("shown")}` : size
  }

  // The library has already moved the dashboard in `list`; its new neighbours give the new key
  function onUpdate(event: DraggableEvent<DashboardRecord>) {
    // Esc, or a release outside the list (see NotesGrid)
    if ((event as DraggableEvent<DashboardRecord> & { originalEvent?: Event }).originalEvent?.type === "dragend") {
      list.value = notesStore.liveDashboards
      return
    }

    const index = event.newIndex
    const dashboard = index === undefined ? undefined : list.value[index]
    if (index === undefined || !dashboard) {
      return
    }

    const sortKey = keyForDrop(list.value, notesStore.liveDashboards, index)
    if (sortKey !== undefined) {
      void notesStore.updateDashboard(dashboard.id, { sortKey })
    }
  }

  function onStart() {
    dragging = true
  }

  function onEnd() {
    dragging = false
    if (stale) {
      stale = false
      list.value = notesStore.liveDashboards
    }
  }

  function startAdd() {
    editing.value = undefined
    dialogVisible.value = true
  }

  function startEdit(dashboard: DashboardRecord) {
    editing.value = dashboard
    dialogVisible.value = true
  }

  // A new size scales the stored layout with it, in the same change
  async function save(values: GridSize & { name: string }) {
    if (!editing.value) {
      const id = await notesStore.addDashboard(values)
      appStore.dashboardId ??= id
      return
    }

    await notesStore.updateDashboard(editing.value.id, dashboard => ({ ...values, items: scaleItems(dashboard.items, dashboard, values) }))
  }
</script>

<style scoped>
  .settings-dashboards__handle {
    cursor: grab;
    height: 40px;
    touch-action: none;
    width: 32px;
  }

  /* Leaves more room for the texts on phones */
  @media (max-width: 599.98px) {
    .settings-dashboards {
      --v-list-prepend-gap: 12px;
    }

    .settings-dashboards__button {
      width: 40px;
    }
  }
</style>

<i18n lang="json" locale="en">
{
  "title": "Dashboards",
  "subtitle": "Where the notes sit in the Dashboard view, shared by your devices",
  "empty": "No dashboards yet",
  "add": "New dashboard",
  "edit": "Edit",
  "move": "Move",
  "shown": "shown on this device",
  "deleteTitle": "Delete dashboard",
  "deleteMessage": "Delete the dashboard \"{name}\"? Its layout is lost; the notes are kept."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Irányítópultok",
  "subtitle": "Hol vannak a jegyzetek az Irányítópult nézetben; közös az eszközein",
  "empty": "Még nincs irányítópult",
  "add": "Új irányítópult",
  "edit": "Szerkesztés",
  "move": "Áthelyezés",
  "shown": "ezen az eszközön látszik",
  "deleteTitle": "Irányítópult törlése",
  "deleteMessage": "Törli a(z) „{name}” irányítópultot? Az elrendezése elvész, a jegyzetek megmaradnak."
}
</i18n>
