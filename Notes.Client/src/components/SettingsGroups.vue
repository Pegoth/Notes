<template>
  <v-card
    id="groups"
    class="settings-groups"
    prepend-icon="mdi-folder-multiple-outline"
    :subtitle="t('subtitle')"
    :title="t('title')"
  >
    <v-list>
      <!-- Dragged by the handle; the new neighbours give the group its new key -->
      <VueDraggable
        v-model="list"
        :animation="150"
        handle=".settings-groups__handle"
        @end="onEnd"
        @start="onStart"
        @update="onUpdate"
      >
        <v-list-item
          v-for="group in list"
          :key="group.id"
          :subtitle="subtitleOf(group)"
          :title="group.name"
        >
          <template #prepend>
            <div :aria-label="t('move')" class="settings-groups__handle d-flex align-center justify-center me-2" role="button">
              <v-icon icon="mdi-drag-vertical" />
            </div>

            <v-icon :icon="group.hiddenFromHome ? 'mdi-folder-hidden' : 'mdi-folder-outline'" />
          </template>

          <template #append>
            <Tooltip location="left" :text="group.hiddenFromHome ? t('show') : t('hide')">
              <template #activator="{ props: tooltipProps }">
                <v-btn
                  :aria-label="group.hiddenFromHome ? t('show') : t('hide')"
                  class="settings-groups__button"
                  :icon="group.hiddenFromHome ? 'mdi-eye-off-outline' : 'mdi-eye-outline'"
                  variant="text"
                  v-bind="tooltipProps"
                  @click="notesStore.updateGroup(group.id, { hiddenFromHome: !group.hiddenFromHome })"
                />
              </template>
            </Tooltip>

            <Tooltip location="left" :text="t('rename')">
              <template #activator="{ props: tooltipProps }">
                <v-btn
                  :aria-label="t('rename')"
                  class="settings-groups__button"
                  icon="mdi-pencil-outline"
                  variant="text"
                  v-bind="tooltipProps"
                  @click="startRename(group)"
                />
              </template>
            </Tooltip>

            <ConfirmDialog :title="t('deleteTitle')" @confirm="notesStore.deleteGroup(group.id)">
              <template #activator="{ props: confirmProps }">
                <Tooltip location="left" :text="t('delete')">
                  <template #activator="{ props: tooltipProps }">
                    <v-btn
                      :aria-label="t('delete')"
                      class="settings-groups__button"
                      color="error"
                      icon="mdi-delete-outline"
                      variant="text"
                      v-bind="mergeProps(confirmProps, tooltipProps ?? {})"
                    />
                  </template>
                </Tooltip>
              </template>

              {{ t("deleteMessage", { name: group.name }) }}
            </ConfirmDialog>
          </template>
        </v-list-item>
      </VueDraggable>

      <v-list-item v-if="notesStore.liveGroups.length === 0" disabled :title="t('empty')" />
    </v-list>

    <v-divider />

    <v-card-actions>
      <v-spacer />

      <v-btn
        color="primary"
        prepend-icon="mdi-folder-plus-outline"
        :text="t('add')"
        variant="tonal"
        @click="startAdd"
      />
    </v-card-actions>

    <GroupNameDialog v-model="dialogVisible" :name="renaming?.name" @save="save" />
  </v-card>
</template>

<script setup lang="ts">
  import type { GroupRecord } from "@/db/database.ts"
  import { mergeProps } from "vue"
  import { type DraggableEvent, VueDraggable } from "vue-draggable-plus"
  import { useNotesStore } from "@/stores/notes.ts"
  import { keyForDrop } from "@/sync/keys.ts"

  const { t } = useI18n()
  const notesStore = useNotesStore()
  const dialogVisible = ref(false)
  // The group being renamed; undefined while adding one
  const renaming = ref<GroupRecord>()
  // The displayed order. The drag library reorders it on drop, before the new key reaches the database.
  const list = ref<GroupRecord[]>([])
  let dragging = false
  // The groups changed during a drag
  let stale = false

  // Changes that arrive during a drag wait for the drop, so the list doesn't change under the dragged row
  watch(() => notesStore.liveGroups, groups => {
    if (dragging) {
      stale = true
    } else {
      list.value = groups
    }
  }, { immediate: true })

  const noteCounts = computed(() => {
    const counts = new Map<string, number>()
    for (const note of notesStore.liveNotes) {
      if (note.groupId) {
        counts.set(note.groupId, (counts.get(note.groupId) ?? 0) + 1)
      }
    }

    return counts
  })

  function subtitleOf(group: GroupRecord) {
    const count = t("noteCount", noteCounts.value.get(group.id) ?? 0)
    return group.hiddenFromHome ? `${count} · ${t("hidden")}` : count
  }

  // The library has already moved the group in `list`; its new neighbours give the new key
  function onUpdate(event: DraggableEvent<GroupRecord>) {
    // Esc, or a release outside the list (see NotesGrid)
    if ((event as DraggableEvent<GroupRecord> & { originalEvent?: Event }).originalEvent?.type === "dragend") {
      list.value = notesStore.liveGroups
      return
    }

    const index = event.newIndex
    const group = index === undefined ? undefined : list.value[index]
    if (index === undefined || !group) {
      return
    }

    const sortKey = keyForDrop(list.value, notesStore.liveGroups, index)
    if (sortKey !== undefined) {
      void notesStore.updateGroup(group.id, { sortKey })
    }
  }

  function onStart() {
    dragging = true
  }

  function onEnd() {
    dragging = false
    if (stale) {
      stale = false
      list.value = notesStore.liveGroups
    }
  }

  function startAdd() {
    renaming.value = undefined
    dialogVisible.value = true
  }

  function startRename(group: GroupRecord) {
    renaming.value = group
    dialogVisible.value = true
  }

  async function save(name: string) {
    await (renaming.value ? notesStore.updateGroup(renaming.value.id, { name }) : notesStore.addGroup(name))
  }
</script>

<style scoped>
  .settings-groups__handle {
    cursor: grab;
    height: 40px;
    touch-action: none;
    width: 32px;
  }

  /* Leaves more room for the texts on phones */
  @media (max-width: 599.98px) {
    .settings-groups {
      --v-list-prepend-gap: 12px;
    }

    .settings-groups__button {
      width: 40px;
    }
  }
</style>

<i18n lang="json" locale="en">
{
  "title": "Groups",
  "subtitle": "A note can be in one group",
  "noteCount": "No notes | 1 note | {n} notes",
  "empty": "No groups yet",
  "add": "New group",
  "rename": "Rename",
  "move": "Move",
  "hide": "Hide from the home page",
  "show": "Show on the home page",
  "hidden": "not on the home page",
  "deleteTitle": "Delete group",
  "deleteMessage": "Delete the group \"{name}\"? Its notes are kept, without a group."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Csoportok",
  "subtitle": "Egy jegyzet egy csoportba tartozhat",
  "noteCount": "Nincs jegyzet | {n} jegyzet | {n} jegyzet",
  "empty": "Még nincsenek csoportok",
  "add": "Új csoport",
  "rename": "Átnevezés",
  "move": "Áthelyezés",
  "hide": "Elrejtés a kezdőlapról",
  "show": "Megjelenítés a kezdőlapon",
  "hidden": "nem látszik a kezdőlapon",
  "deleteTitle": "Csoport törlése",
  "deleteMessage": "Törli a(z) „{name}” csoportot? A jegyzetei megmaradnak, csoport nélkül."
}
</i18n>
