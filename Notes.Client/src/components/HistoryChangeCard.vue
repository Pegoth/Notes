<template>
  <v-card class="history-card d-flex flex-column" :class="{ 'history-card--full': full, 'history-card--deleted': change.kind === 'Deleted' }" variant="outlined">
    <div class="d-flex align-start">
      <v-card-title class="history-card__title text-wrap flex-grow-1">
        <template v-if="hasTitle"><span
          v-for="(segment, index) in diff.title"
          :key="index"
          :class="`history-card__word--${segment.kind}`"
        >{{ segment.text }}</span></template>

        <span v-else class="text-medium-emphasis font-italic">{{ t("untitled") }}</span>
      </v-card-title>

      <!-- An edit shows itself in the diff, and the dot says that its notes are from before history -->
      <v-chip
        v-if="kindColor !== undefined"
        class="ma-2 flex-none"
        :color="kindColor"
        label
        size="small"
        :text="t(`kinds.${change.kind}`)"
      />
    </div>

    <!-- Scrolls in the card view; the continuous view shows it whole -->
    <div class="history-card__content px-4">
      <div v-if="incomparable" class="text-medium-emphasis text-body-2 font-italic mb-2">{{ t("incomparable") }}</div>
      <HistoryDiff :fold="change.before !== null && (change.kind === 'Edited' || change.kind === 'Restored')" :parts="diff.parts" />
      <div v-if="empty" class="text-medium-emphasis text-body-2 font-italic">{{ t("empty") }}</div>
    </div>

    <div class="d-flex align-center flex-wrap px-2 pb-2 pt-2 ga-1 mt-auto">
      <v-chip
        v-if="groupName !== undefined"
        prepend-icon="mdi-folder-outline"
        size="small"
        :text="groupName"
      />

      <!-- Together, so a long group name can't separate them -->
      <div class="d-flex align-center flex-wrap justify-end ga-1 ms-auto">
        <template v-for="button in buttons" :key="button.mode">
          <Tooltip v-if="mobile" location="top" :text="button.text">
            <template #activator="{ props: tooltipProps }">
              <v-btn
                :aria-label="button.text"
                density="comfortable"
                :icon="button.icon"
                size="small"
                variant="text"
                v-bind="tooltipProps"
                @click="emit('restore', change, button.mode)"
              />
            </template>
          </Tooltip>

          <v-btn
            v-else
            :prepend-icon="button.icon"
            size="small"
            :text="button.text"
            variant="text"
            @click="emit('restore', change, button.mode)"
          />
        </template>
      </div>
    </div>
  </v-card>
</template>

<script setup lang="ts">
  import type { ChangeKind, NoteChange } from "@/utils/historyState.ts"
  import { useDisplay } from "vuetify/framework"
  import { diffNote } from "@/utils/noteDiff.ts"

  const props = defineProps<{
    change: NoteChange
    // Shown as a chip when set
    groupName?: string
    // Shows the whole change at its natural height (the continuous view)
    full?: boolean
    // The buttons to show
    actions: ("undo" | "restore")[]
  }>()

  const emit = defineEmits<{
    restore: [change: NoteChange, mode: "undo" | "restore"]
  }>()

  const { t } = useI18n()
  const { mobile } = useDisplay()

  // The kinds that get a chip
  const kindColors: Partial<Record<ChangeKind, string>> = {
    Created: "success",
    Deleted: "error",
    Restored: "primary"
  }
  const kindColor = computed(() => kindColors[props.change.kind])

  const buttons = computed(() => props.actions.map(mode => mode === "undo"
    ? { mode, icon: "mdi-undo", text: t("undo") }
    : { mode, icon: "mdi-restore", text: props.change.kind === "Deleted" ? t("restoreNote") : t("restore") }))

  // The version before this one is no longer kept
  const incomparable = computed(() => props.change.before === null && (props.change.kind === "Edited" || props.change.kind === "Restored"))

  // An imported note is shown as it was, without marks, and so is a change with nothing to compare it with
  const diff = computed(() => props.change.kind === "Imported" || incomparable.value ? diffNote(props.change.after, props.change.after) : diffNote(props.change.before, props.change.after))
  const hasTitle = computed(() => diff.value.title.some(segment => segment.text.trim() !== ""))
  const empty = computed(() => diff.value.parts.every(part => part.type === "Text" ? part.lines.length === 0 : part.rows.length === 0))
</script>

<style scoped>
  .history-card {
    max-height: 360px;
  }

  .history-card--full {
    max-height: none;
  }

  /* A deleted note is all removed: a faint tint marks the whole card, and the removed text keeps its stronger red */
  .history-card--deleted {
    background-color: rgba(var(--v-theme-error), 0.06);
    border-color: rgba(var(--v-theme-error), 0.6);
  }

  .history-card__title {
    font-size: 1.05rem;
    line-height: 1.4;
    overflow-wrap: anywhere;
  }

  .history-card__content {
    flex: 0 1 auto;
    min-height: 0;
    overflow-y: auto;
    scrollbar-width: thin;
  }

  /* As on the note cards: touch screens would draw the bar only while scrolling */
  @media (pointer: coarse) {
    .history-card__content {
      scrollbar-width: auto;
    }

    .history-card__content::-webkit-scrollbar {
      width: 4px;
    }

    .history-card__content::-webkit-scrollbar-thumb {
      background-color: rgba(var(--v-theme-on-surface), 0.35);
      border-radius: 2px;
    }
  }

  .history-card--full .history-card__content {
    overflow: visible;
  }

  .history-card__word--added {
    background-color: rgba(var(--v-theme-success), 0.32);
  }

  .history-card__word--removed {
    background-color: rgba(var(--v-theme-error), 0.32);
    text-decoration: line-through;
  }
</style>

<i18n lang="json" locale="en">
{
  "untitled": "Untitled",
  "undo": "Undo this change",
  "restore": "Restore this version",
  "restoreNote": "Restore note",
  "empty": "Empty note",
  "incomparable": "The version before this one is no longer kept, so the changes can't be marked.",
  "kinds": {
    "Created": "Created",
    "Deleted": "Deleted",
    "Restored": "Restored"
  }
}
</i18n>

<i18n lang="json" locale="hu">
{
  "untitled": "Névtelen",
  "undo": "A változás visszavonása",
  "restore": "A változat visszaállítása",
  "restoreNote": "A jegyzet visszaállítása",
  "empty": "Üres jegyzet",
  "incomparable": "Az ez előtti változat már nincs meg, ezért a változások nem jelölhetők.",
  "kinds": {
    "Created": "Létrehozva",
    "Deleted": "Törölve",
    "Restored": "Visszaállítva"
  }
}
</i18n>
