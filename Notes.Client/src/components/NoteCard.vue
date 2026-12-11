<template>
  <v-card class="note-card d-flex flex-column" :class="{ 'note-card--full': full }" :data-note-id="note.id" variant="outlined">
    <div class="d-flex align-start">
      <v-card-title v-if="note.title.trim()" class="note-card__title text-wrap flex-grow-1">{{ note.title }}</v-card-title>
      <v-spacer v-else />

      <Tooltip location="bottom" :text="t('edit')">
        <template #activator="{ props: tooltipProps }">
          <v-btn
            :aria-label="t('edit')"
            class="ma-1"
            density="comfortable"
            icon="mdi-pencil-outline"
            size="small"
            variant="text"
            v-bind="tooltipProps"
            @click="open(note.id)"
          />
        </template>
      </Tooltip>
    </div>

    <!-- Scrolls in the card view; the continuous view shows it whole -->
    <div class="note-card__content px-4">
      <div v-if="note.type === 'Text'" class="note-card__text text-body-2">{{ note.text }}</div>
      <ChecklistPreview v-else :items="note.items ?? []" :note-id="note.id" />

      <div v-if="empty" class="text-medium-emphasis text-body-2 font-italic">{{ t("empty") }}</div>
    </div>

    <div class="d-flex align-center px-2 pb-1 pt-2 ga-1 mt-auto">
      <v-chip
        v-if="groupName !== undefined"
        class="note-card__group"
        prepend-icon="mdi-folder-outline"
        size="small"
        :text="groupName"
        :to="`/groups/${note.groupId}`"
      />

      <v-spacer />

      <div :aria-label="t('move')" class="note-card__handle d-flex align-center justify-center" role="button">
        <v-icon icon="mdi-drag" />
      </div>
    </div>
  </v-card>
</template>

<script setup lang="ts">
  import type { NoteRecord } from "@/db/database.ts"
  import { useNoteDialog } from "@/composables/useNoteDialog.ts"
  import { isNoteEmpty } from "@/utils/noteContent.ts"

  const props = defineProps<{
    note: NoteRecord
    // Shown as a chip when set
    groupName?: string
    // Shows the whole note at its natural height (the continuous view)
    full?: boolean
  }>()

  const { t } = useI18n()
  const { open } = useNoteDialog()

  const empty = computed(() => isNoteEmpty(props.note))
</script>

<style scoped>
  .note-card {
    max-height: 360px;
  }

  .note-card--full {
    max-height: none;
  }

  .note-card__title {
    font-size: 1.05rem;
    line-height: 1.4;
    overflow-wrap: anywhere;
  }

  .note-card:not(.note-card--full) .note-card__title {
    display: -webkit-box;
    -webkit-box-orient: vertical;
    -webkit-line-clamp: 3;
    overflow: hidden;
  }

  .note-card__content {
    flex: 0 1 auto;
    min-height: 0;
    overflow-y: auto;
    scrollbar-width: thin;
  }

  .note-card--full .note-card__content {
    overflow: visible;
  }

  .note-card__text {
    overflow-wrap: anywhere;
    white-space: pre-wrap;
  }

  .note-card__group {
    max-width: calc(100% - 48px);
  }

  .note-card__handle {
    cursor: grab;
    height: 40px;
    touch-action: none;
    width: 40px;
  }
</style>

<i18n lang="json" locale="en">
{
  "edit": "Edit",
  "empty": "Empty note",
  "move": "Move"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "edit": "Szerkesztés",
  "empty": "Üres jegyzet",
  "move": "Áthelyezés"
}
</i18n>
