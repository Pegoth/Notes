<template>
  <HistoryCard
    :actions="actions"
    :full="full"
    :kind="change.kind"
    :restore-deleted-text="t('restoreNote')"
    :title="diff.title"
    @restore="mode => emit('restore', change, mode)"
  >
    <template #chips>
      <v-chip
        v-if="pinChanged"
        label
        :prepend-icon="change.after!.pinned ? 'mdi-pin' : 'mdi-pin-off'"
        size="small"
        :text="change.after!.pinned ? t('pinned') : t('unpinned')"
      />
    </template>

    <HistoryDiff :fold="change.kind === 'Edited'" :parts="diff.parts" />
    <div v-if="empty" class="text-medium-emphasis font-italic">{{ t("empty") }}</div>

    <template #footer>
      <!-- A move shows both groups; otherwise the group the note was in -->
      <v-chip v-if="moved" class="history-change__group" prepend-icon="mdi-folder-move-outline" size="small">
        <span class="text-truncate">{{ nameOf(change.before!.groupId) }}</span>
        <v-icon :aria-label="t('movedTo')" class="mx-1" icon="mdi-arrow-right" size="x-small" />
        <span class="text-truncate">{{ nameOf(change.after!.groupId) }}</span>
      </v-chip>

      <v-chip
        v-else-if="groupId !== null"
        class="history-change__group"
        prepend-icon="mdi-folder-outline"
        size="small"
        :text="nameOf(groupId)"
      />
    </template>
  </HistoryCard>
</template>

<script setup lang="ts">
  import type { RestoreMode } from "@/components/HistoryCard.vue"
  import type { NoteChange } from "@/utils/historyState.ts"
  import { diffNote } from "@/utils/noteDiff.ts"

  const props = defineProps<{
    change: NoteChange
    // The names of the groups, deleted ones included
    groupNames: ReadonlyMap<string, string>
    // Shows the whole change at its natural height (the continuous view)
    full?: boolean
    // The buttons to show
    actions: RestoreMode[]
  }>()

  const emit = defineEmits<{
    restore: [change: NoteChange, mode: RestoreMode]
  }>()

  const { t } = useI18n()

  const isEdit = computed(() => props.change.kind === "Edited")
  const moved = computed(() => isEdit.value && props.change.before!.groupId !== props.change.after!.groupId)
  const pinChanged = computed(() => isEdit.value && props.change.before!.pinned !== props.change.after!.pinned)
  const groupId = computed(() => (props.change.after ?? props.change.before!).groupId)

  // A note that came back is shown as it came back, without marks
  const diff = computed(() => diffNote(props.change.kind === "Restored" ? props.change.after : props.change.before, props.change.after))
  const empty = computed(() => diff.value.parts.every(part => part.type === "Text" ? part.lines.length === 0 : part.rows.length === 0))

  function nameOf(id: string | null) {
    return id === null ? t("noGroup") : props.groupNames.get(id) ?? t("unknownGroup")
  }
</script>

<style scoped>
  /* Two long names shrink instead of widening the card */
  .history-change__group {
    max-width: 100%;
  }

  .history-change__group :deep(.v-chip__content) {
    min-width: 0;
  }
</style>

<i18n lang="json" locale="en">
{
  "restoreNote": "Restore note",
  "empty": "Empty note",
  "pinned": "Pinned",
  "unpinned": "Unpinned",
  "movedTo": "moved to",
  "noGroup": "No group",
  "unknownGroup": "Deleted group"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "restoreNote": "A jegyzet visszaállítása",
  "empty": "Üres jegyzet",
  "pinned": "Kitűzve",
  "unpinned": "Kitűzés levéve",
  "movedTo": "áthelyezve ide:",
  "noGroup": "Nincs csoport",
  "unknownGroup": "Törölt csoport"
}
</i18n>
