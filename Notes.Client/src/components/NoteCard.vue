<template>
  <v-card class="note-card d-flex flex-column" :data-note-id="note.id" variant="outlined" @click="open(note.id)">
    <v-card-title v-if="note.title.trim()" class="note-card__title text-wrap">{{ note.title }}</v-card-title>

    <div ref="content" class="note-card__content px-4" :class="{ 'note-card__content--faded': overflowing, 'pt-4': !note.title.trim() }">
      <div ref="inner">
        <div v-if="note.type === 'Text'" class="note-card__text text-body-2">{{ note.text }}</div>
        <ChecklistPreview v-else :items="note.items ?? []" :limit="previewLimit" :note-id="note.id" />

        <div v-if="empty" class="text-medium-emphasis text-body-2 font-italic">{{ t("empty") }}</div>
      </div>
    </div>

    <div class="d-flex align-center px-2 pb-1 pt-2 ga-1 mt-auto">
      <v-chip
        v-if="groupName !== undefined"
        class="note-card__group"
        prepend-icon="mdi-folder-outline"
        size="small"
        :text="groupName"
        :to="`/groups/${note.groupId}`"
        @click.stop
      />

      <!-- Outside the faded content, so it stays readable -->
      <span v-if="hiddenCount > 0" class="text-medium-emphasis text-body-2 ms-2">{{ t("more", hiddenCount) }}</span>

      <v-spacer />

      <div :aria-label="t('move')" class="note-card__handle d-flex align-center justify-center" role="button" @click.stop>
        <v-icon icon="mdi-drag" />
      </div>
    </div>
  </v-card>
</template>

<script setup lang="ts">
  import type { NoteRecord } from "@/db/database.ts"
  import { useMediaQuery, useResizeObserver } from "@vueuse/core"
  import { useNoteDialog } from "@/composables/useNoteDialog.ts"
  import { countVisible } from "@/utils/checklistTree.ts"
  import { isNoteEmpty } from "@/utils/noteContent.ts"

  const props = defineProps<{
    note: NoteRecord
    // Shown as a chip when set
    groupName?: string
  }>()

  const { t } = useI18n()
  // Touch screens get taller checklist rows (40 px touch targets), so fewer fit
  const coarsePointer = useMediaQuery("(pointer: coarse)")
  // The checklist entries a card shows; about as many as fit in its height
  const previewLimit = computed(() => coarsePointer.value ? 7 : 10)
  const { open } = useNoteDialog()
  const content = useTemplateRef("content")
  const inner = useTemplateRef("inner")
  // The content is taller than the card allows, so its end fades out
  const overflowing = ref(false)

  const empty = computed(() => isNoteEmpty(props.note))
  // Checklist entries left out of the preview (collapsed entries' children don't count)
  const hiddenCount = computed(() => props.note.type === "Checklist" ? Math.max(0, countVisible(props.note.items ?? []) - previewLimit.value) : 0)

  useResizeObserver(inner, () => {
    overflowing.value = !!content.value && !!inner.value && inner.value.offsetHeight > content.value.clientHeight
  })
</script>

<style scoped>
  .note-card {
    max-height: 360px;
  }

  .note-card__title {
    display: -webkit-box;
    -webkit-box-orient: vertical;
    -webkit-line-clamp: 3;
    font-size: 1.05rem;
    line-height: 1.4;
    overflow: hidden;
    overflow-wrap: anywhere;
  }

  .note-card__content {
    flex: 0 1 auto;
    min-height: 0;
    overflow: hidden;
  }

  .note-card__content--faded {
    mask-image: linear-gradient(to bottom, black calc(100% - 48px), transparent);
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
  "empty": "Empty note",
  "move": "Move",
  "more": "+{n} more"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "empty": "Üres jegyzet",
  "move": "Áthelyezés",
  "more": "+{n} további"
}
</i18n>
