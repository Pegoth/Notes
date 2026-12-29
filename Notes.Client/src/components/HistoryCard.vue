<template>
  <!-- What the cards of the History page share: the marked title, what happened, and the buttons -->
  <v-card class="history-card d-flex flex-column" :class="{ 'history-card--full': full, 'history-card--deleted': kind === 'Deleted' }" variant="outlined">
    <div class="d-flex align-start">
      <!-- Only a group's name has an icon -->
      <v-card-title class="history-card__title text-wrap flex-grow-1" :class="{ 'note-text': !icon }">
        <v-icon
          v-if="icon"
          :aria-label="iconLabel"
          class="me-1"
          :icon="icon"
          role="img"
          size="small"
        />

        <template v-if="hasTitle"><span
          v-for="(segment, index) in title"
          :key="index"
          :class="`history-card__word--${segment.kind}`"
        >{{ segment.text }}</span></template>

        <span v-else class="text-medium-emphasis font-italic">{{ t("untitled") }}</span>
      </v-card-title>

      <div class="d-flex flex-column align-end flex-shrink-0 ga-1 ma-2">
        <!-- An edit shows itself in the diff -->
        <v-chip
          v-if="kindColor !== undefined"
          :color="kindColor"
          label
          size="small"
          :text="t(`kinds.${kind}`)"
        />

        <slot name="chips" />
      </div>
    </div>

    <!-- Scrolls in the card view; the continuous view shows it whole -->
    <div class="history-card__content px-4">
      <slot />
    </div>

    <div class="d-flex align-center flex-wrap px-2 pb-2 pt-2 ga-1 mt-auto">
      <slot name="footer" />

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
                @click="emit('restore', button.mode)"
              />
            </template>
          </Tooltip>

          <v-btn
            v-else
            :prepend-icon="button.icon"
            size="small"
            :text="button.text"
            variant="text"
            @click="emit('restore', button.mode)"
          />
        </template>
      </div>
    </div>
  </v-card>
</template>

<script lang="ts">
  import type { ChangeKind } from "@/utils/historyState.ts"
  import type { Segment } from "@/utils/noteDiff.ts"
</script>

<script setup lang="ts">
  import { useDisplay } from "vuetify/framework"

  // Undo what a change did, or restore how things were after it (for a delete, before it)
  export type RestoreMode = "undo" | "restore"

  const props = defineProps<{
    kind: ChangeKind
    title: Segment[]
    // Drawn before the title
    icon?: string
    iconLabel?: string
    // Shows the whole change at its natural height (the continuous view)
    full?: boolean
    // The buttons to show
    actions: RestoreMode[]
    // The restore button's text for something deleted
    restoreDeletedText: string
  }>()

  const emit = defineEmits<{
    restore: [mode: RestoreMode]
  }>()

  const { t } = useI18n()
  const { mobile } = useDisplay()

  // The kinds that get a chip
  const kindColors: Partial<Record<ChangeKind, string>> = {
    Created: "success",
    Deleted: "error",
    Restored: "primary"
  }
  const kindColor = computed(() => kindColors[props.kind])
  const hasTitle = computed(() => props.title.some(segment => segment.text.trim() !== ""))

  const buttons = computed(() => props.actions.map(mode => mode === "undo"
    ? { mode, icon: "mdi-undo", text: t("undo") }
    : { mode, icon: "mdi-restore", text: props.kind === "Deleted" ? props.restoreDeletedText : t("restore") }))
</script>

<style scoped>
  /* The note cards' height is the most here: many changes (a group's) are short, and a fixed height would leave them empty */
  .history-card {
    max-height: var(--card-height);
  }

  .history-card--full {
    max-height: none;
  }

  /* Something deleted is all removed: a faint tint marks the whole card, and the removed text keeps its stronger red */
  .history-card--deleted {
    background-color: rgba(var(--v-theme-error), 0.06);
    border-color: rgba(var(--v-theme-error), 0.6);
  }

  /* As on the notes' cards: a long title wraps instead of pushing the chips out */
  .history-card__title {
    flex-shrink: 1;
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
  "kinds": {
    "Created": "Létrehozva",
    "Deleted": "Törölve",
    "Restored": "Visszaállítva"
  }
}
</i18n>
