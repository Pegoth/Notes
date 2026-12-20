<template>
  <HistoryCard
    :actions="actions"
    :full="full"
    icon="mdi-folder-outline"
    :icon-label="t('group')"
    :kind="change.kind"
    :restore-deleted-text="t('restoreGroup')"
    :title="title"
    @restore="mode => emit('restore', change, mode)"
  >
    <template v-if="change.notes.length > 0">
      <div class="text-medium-emphasis">{{ t(change.kind === "Deleted" ? "leftWithout" : "cameBack", change.notes.length) }}</div>

      <ul class="history-group__notes">
        <li v-for="note in change.notes" :key="note.id" :class="{ 'text-medium-emphasis font-italic': !note.title.trim() }">{{ note.title.trim() || t("untitled") }}</li>
      </ul>
    </template>

    <div v-else-if="change.kind === 'Deleted'" class="text-medium-emphasis">{{ t("withoutNotes") }}</div>

    <template #footer>
      <v-chip
        v-if="hiddenChanged"
        :prepend-icon="change.after!.hiddenFromHome ? 'mdi-eye-off-outline' : 'mdi-eye-outline'"
        size="small"
        :text="change.after!.hiddenFromHome ? t('hidden') : t('shown')"
      />
    </template>
  </HistoryCard>
</template>

<script setup lang="ts">
  import type { RestoreMode } from "@/components/HistoryCard.vue"
  import type { GroupChange } from "@/utils/historyState.ts"
  import { diffWords } from "@/utils/noteDiff.ts"

  const props = defineProps<{
    change: GroupChange
    // Shows the whole change at its natural height (the continuous view)
    full?: boolean
    // The buttons to show
    actions: RestoreMode[]
  }>()

  const emit = defineEmits<{
    restore: [change: GroupChange, mode: RestoreMode]
  }>()

  const { t } = useI18n()

  // As for notes: a new name stays plain, a deleted group's is removed
  const title = computed(() => {
    const { before, after } = props.change
    return diffWords(before?.name ?? after!.name, after?.name ?? "")
  })
  const hiddenChanged = computed(() => props.change.kind === "Edited"
    ? props.change.before!.hiddenFromHome !== props.change.after!.hiddenFromHome
    : props.change.after?.hiddenFromHome)
</script>

<style scoped>
  .history-group__notes {
    margin-block: 4px;
    overflow-wrap: anywhere;
    padding-inline-start: 20px;
  }
</style>

<i18n lang="json" locale="en">
{
  "restoreGroup": "Restore group",
  "untitled": "Untitled",
  "hidden": "Hidden from the home page",
  "shown": "Shown on the home page",
  "leftWithout": "Its note was left without a group: | Its {n} notes were left without a group:",
  "cameBack": "A note came back with it: | {n} notes came back with it:",
  "withoutNotes": "It had no notes.",
  "group": "Group"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "restoreGroup": "A csoport visszaállítása",
  "untitled": "Névtelen",
  "hidden": "Elrejtve a kezdőlapról",
  "shown": "Megjelenik a kezdőlapon",
  "leftWithout": "A jegyzete csoport nélkül maradt: | A(z) {n} jegyzete csoport nélkül maradt:",
  "cameBack": "Egy jegyzet visszakerült bele: | {n} jegyzet visszakerült bele:",
  "withoutNotes": "Nem volt benne jegyzet.",
  "group": "Csoport"
}
</i18n>
