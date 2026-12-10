<template>
  <v-card id="groups" prepend-icon="mdi-folder-multiple-outline" :subtitle="t('subtitle')" :title="t('title')">
    <v-list>
      <v-list-item
        v-for="group in notesStore.liveGroups"
        :key="group.id"
        prepend-icon="mdi-folder-outline"
        :subtitle="t('noteCount', noteCounts.get(group.id) ?? 0)"
        :title="group.name"
      >
        <template #append>
          <Tooltip location="left" :text="t('rename')">
            <template #activator="{ props: tooltipProps }">
              <v-btn
                :aria-label="t('rename')"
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
  import { useNotesStore } from "@/stores/notes.ts"

  const { t } = useI18n()
  const notesStore = useNotesStore()
  const dialogVisible = ref(false)
  // The group being renamed; undefined while adding one
  const renaming = ref<GroupRecord>()

  const noteCounts = computed(() => {
    const counts = new Map<string, number>()
    for (const note of notesStore.liveNotes) {
      if (note.groupId) {
        counts.set(note.groupId, (counts.get(note.groupId) ?? 0) + 1)
      }
    }

    return counts
  })

  function startAdd() {
    renaming.value = undefined
    dialogVisible.value = true
  }

  function startRename(group: GroupRecord) {
    renaming.value = group
    dialogVisible.value = true
  }

  async function save(name: string) {
    await (renaming.value ? notesStore.renameGroup(renaming.value.id, name) : notesStore.addGroup(name))
  }
</script>

<i18n lang="json" locale="en">
{
  "title": "Groups",
  "subtitle": "A note can be in one group",
  "noteCount": "No notes | 1 note | {n} notes",
  "empty": "No groups yet",
  "add": "New group",
  "rename": "Rename",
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
  "deleteTitle": "Csoport törlése",
  "deleteMessage": "Törli a(z) „{name}” csoportot? A jegyzetei megmaradnak, csoport nélkül."
}
</i18n>
