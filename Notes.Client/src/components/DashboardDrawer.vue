<template>
  <!-- Beside the dashboard: a strip with the open button, or the drawer's notes. Its notes aren't on the grid; new notes wait here. -->
  <div class="dashboard-drawer" :class="{ 'dashboard-drawer--open': open, 'dashboard-drawer--target': target !== undefined }">
    <template v-if="open">
      <div class="dashboard-drawer__header d-flex align-center ga-1 pa-1">
        <Tooltip :text="t('close')">
          <template #activator="{ props: tooltipProps }">
            <v-btn
              :aria-label="t('close')"
              density="comfortable"
              icon="mdi-chevron-right"
              variant="text"
              v-bind="tooltipProps"
              @click="emit('update:open', false)"
            />
          </template>
        </Tooltip>

        <span class="text-subtitle-2">{{ t("drawer") }}</span>
        <span :aria-label="t('count', notes.length)" class="text-caption text-medium-emphasis">{{ notes.length }}</span>
      </div>

      <div ref="list" class="dashboard-drawer__list px-2 pb-2" @pointerdown="onPointerDown">
        <div
          v-for="note in notes"
          :key="note.id"
          class="dashboard-drawer__item"
          :class="{ 'dashboard-drawer__item--dragged': note.id === draggedId }"
          :data-note-id="note.id"
        >
          <NoteCard compact :group-name="groupNameOf(note)" :note="note">
            <template #actions>
              <Tooltip :text="t('place')">
                <template #activator="{ props: tooltipProps }">
                  <v-btn
                    :aria-label="t('place')"
                    density="comfortable"
                    icon="mdi-arrow-collapse-left"
                    size="small"
                    variant="text"
                    v-bind="tooltipProps"
                    @click="emit('place', note.id)"
                  />
                </template>
              </Tooltip>
            </template>
          </NoteCard>
        </div>

        <p v-if="notes.length === 0" class="text-body-2 text-medium-emphasis pa-2">{{ t("empty") }}</p>

        <!-- Where a dragged note would go -->
        <div v-if="indicatorTop !== undefined" class="dashboard-drawer__indicator" :style="{ top: `${indicatorTop}px` }" />
      </div>
    </template>

    <!-- The number of notes in it under the button -->
    <div v-else ref="tab" class="d-flex flex-column align-center pt-1">
      <Tooltip :text="t('open')">
        <template #activator="{ props: tooltipProps }">
          <v-btn
            :aria-label="t('open')"
            density="comfortable"
            icon="mdi-chevron-left"
            variant="text"
            v-bind="tooltipProps"
            @click="emit('update:open', true)"
          />
        </template>
      </Tooltip>

      <span v-if="notes.length > 0" :aria-label="t('count', notes.length)" class="text-caption text-medium-emphasis">{{ notes.length }}</span>
    </div>
  </div>
</template>

<script setup lang="ts">
  import type { NoteRecord } from "@/db/database.ts"

  const props = defineProps<{
    // The drawer's notes, in its order
    notes: NoteRecord[]
    open: boolean
    // The note being dragged, dimmed where it was
    draggedId?: string
    // The group names, for the chips of the home page's notes; none on a group page
    groupNames?: Map<string, string>
  }>()

  const emit = defineEmits<{
    "update:open": [open: boolean]
    // A pointer went down on a note's move handle
    "drag": [event: PointerEvent, noteId: string]
    // Place the note on the grid
    "place": [noteId: string]
  }>()

  const { t } = useI18n()
  const list = useTemplateRef("list")
  const tab = useTemplateRef("tab")
  // The place a dragged note would take, shown while a drag is over the drawer
  const target = ref<number>()
  // The indicator's height in the list's content
  const indicatorTop = ref<number>()

  function groupNameOf(note: NoteRecord) {
    return note.groupId ? props.groupNames?.get(note.groupId) : undefined
  }

  function onPointerDown(event: PointerEvent) {
    const element = event.target as Element | null
    const noteId = element?.closest(".note-card__handle") ? element.closest<HTMLElement>("[data-note-id]")?.dataset.noteId : undefined
    if (noteId) {
      emit("drag", event, noteId)
    }
  }

  /**
   * The place in the drawer under a point, without the dragged note, which the drawer then shows; undefined when the point isn't over the drawer.
   * The closed drawer's strip takes a note as its first.
   */
  function targetAt(x: number, y: number, draggedId?: string): number | undefined {
    const area = (list.value ?? tab.value)?.closest<HTMLElement>(".dashboard-drawer")
    const rect = area?.getBoundingClientRect()
    if (!rect || x < rect.left || x > rect.right || y < rect.top || y > rect.bottom) {
      clearTarget()
      return undefined
    }

    if (!list.value) {
      target.value = 0
      indicatorTop.value = undefined
      return 0
    }

    const items = [...list.value.querySelectorAll<HTMLElement>(".dashboard-drawer__item")].filter(item => item.dataset.noteId !== draggedId)
    // The first note whose middle is below the point
    let index = items.findIndex(item => {
      const box = item.getBoundingClientRect()
      return box.top + box.height / 2 > y
    })
    if (index === -1) {
      index = items.length
    }

    const listRect = list.value.getBoundingClientRect()
    const edge = items[index - 1]?.getBoundingClientRect().bottom ?? items[0]?.getBoundingClientRect().top ?? listRect.top
    // Halfway into the gap between two notes
    const gap = index > 0 && index < items.length ? (items[index]!.getBoundingClientRect().top - edge) / 2 : 0
    target.value = index
    indicatorTop.value = edge + gap - listRect.top + list.value.scrollTop
    return index
  }

  function clearTarget() {
    target.value = undefined
    indicatorTop.value = undefined
  }

  defineExpose({ targetAt, clearTarget, list })
</script>

<style scoped>
  .dashboard-drawer {
    border-left: thin solid rgba(var(--v-border-color), var(--v-border-opacity));
    display: flex;
    flex: none;
    flex-direction: column;
    min-height: 0;
    transition: background-color 150ms ease;
    width: 44px;
  }

  .dashboard-drawer--open {
    width: 280px;
  }

  /* A dragged note would go here */
  .dashboard-drawer--target {
    background-color: rgba(var(--v-theme-primary), 0.08);
  }

  .dashboard-drawer__list {
    display: flex;
    flex: 1 1 0;
    flex-direction: column;
    gap: 8px;
    min-height: 0;
    overflow-y: auto;
    position: relative;
    scrollbar-width: thin;
  }

  /* Smaller than the notes on the grid, and all the same height */
  .dashboard-drawer__item {
    --card-height: 160px;
    flex: none;
  }

  .dashboard-drawer__item--dragged {
    opacity: 0.4;
  }

  .dashboard-drawer__indicator {
    background-color: rgb(var(--v-theme-primary));
    height: 3px;
    left: 8px;
    margin-top: -2px;
    pointer-events: none;
    position: absolute;
    right: 8px;
  }
</style>

<i18n lang="json" locale="en">
{
  "drawer": "Drawer",
  "open": "Open the drawer",
  "close": "Close the drawer",
  "place": "Place on the dashboard",
  "count": "No notes | 1 note | {n} notes",
  "empty": "Notes in the drawer aren't shown on the dashboard. Drag a note here, or put it here with its button. New notes wait here too."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "drawer": "Fiók",
  "open": "Fiók kinyitása",
  "close": "Fiók becsukása",
  "place": "Kihelyezés az irányítópultra",
  "count": "Nincs jegyzet | 1 jegyzet | {n} jegyzet",
  "empty": "A fiókban lévő jegyzetek nem látszanak az irányítópulton. Húzz ide egy jegyzetet, vagy tedd ide a gombjával. Az új jegyzetek is itt várnak."
}
</i18n>
