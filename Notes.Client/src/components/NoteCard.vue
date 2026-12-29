<template>
  <!-- A click on the card opens the editor, unless this device's setting leaves that to the Edit button, which is shown only then -->
  <v-card
    ref="card"
    class="note-card d-flex flex-column"
    :class="{
      'note-card--full': full,
      'note-card--compact': compact,
      'note-card--clickable': !appStore.openWithEditOnly,
      'shared-note': note.sharedBy,
      'shared-note--ended': note.sharedBy?.ended
    }"
    :data-note-id="note.id"
    variant="outlined"
  >
    <!-- Left out when it would be empty; the content then starts lower -->
    <div v-if="header" class="d-flex align-start">
      <v-card-title v-if="note.title.trim()" class="note-card__title note-text text-wrap flex-grow-1"><HighlightedText :text="note.title" /></v-card-title>
      <v-spacer v-else />

      <!-- The user's own note that others have too -->
      <Tooltip v-if="note.sharing" location="bottom" :text="t(`sharing.${note.sharing}`)">
        <template #activator="{ props: tooltipProps }">
          <span
            :aria-label="t(`sharing.${note.sharing}`)"
            class="note-card__marker d-flex align-center justify-center"
            role="img"
            v-bind="tooltipProps"
          >
            <v-icon :icon="note.sharing === 'Public' ? 'mdi-earth' : 'mdi-account-multiple-outline'" size="small" />
          </span>
        </template>
      </Tooltip>

      <Tooltip v-if="note.pinned" location="bottom" :text="t('pinned')">
        <template #activator="{ props: tooltipProps }">
          <span
            :aria-label="t('pinned')"
            class="note-card__marker d-flex align-center justify-center"
            role="img"
            v-bind="tooltipProps"
          >
            <v-icon icon="mdi-pin" size="small" />
          </span>
        </template>
      </Tooltip>

      <Tooltip v-if="appStore.openWithEditOnly" location="bottom" :text="t('edit')">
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

    <SharedByLabel v-if="note.sharedBy" class="note-card__from px-4 pb-2" :class="{ 'pt-3': !header }" :shared-by="note.sharedBy" />

    <!-- Scrolls in the card view; the continuous view shows it whole -->
    <div class="note-card__content px-4" :class="{ 'pt-3': !header && !note.sharedBy }" @touchstart="onContentTouch">
      <div v-if="note.type === 'Text'" class="note-card__text"><FormattedText :text="note.text ?? ''" :tickable="!isReadOnly(note)" @tick="tick" /></div>
      <ChecklistPreview v-else :items="note.items ?? []" :note-id="note.id" :readonly="isReadOnly(note)" />

      <div v-if="empty" class="text-medium-emphasis font-italic">{{ t("empty") }}</div>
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

      <!-- Buttons of the view the card is in -->
      <slot name="actions" />

      <div :aria-label="t('move')" class="note-card__handle d-flex align-center justify-center" role="button">
        <v-icon icon="mdi-drag" />
      </div>
    </div>
  </v-card>
</template>

<script setup lang="ts">
  import { unrefElement, useEventListener } from "@vueuse/core"
  import { useNoteDialog } from "@/composables/useNoteDialog.ts"
  import { provideSliders } from "@/composables/useSliders.ts"
  import { isReadOnly, type NoteRecord } from "@/db/database.ts"
  import { useAppStore } from "@/stores/app.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { contentTexts, isNoteEmpty } from "@/utils/noteContent.ts"
  import { toggleTick } from "@/utils/textFormat.ts"
  import { rebaseEdit } from "@/utils/textRebase.ts"

  const props = defineProps<{
    note: NoteRecord
    // Shown as a chip when set
    groupName?: string
    // Shows the whole note at its natural height (the continuous view)
    full?: boolean
    // A smaller card, with a one-line title (a dashboard's drawer)
    compact?: boolean
  }>()

  const { t } = useI18n()
  const appStore = useAppStore()
  const notesStore = useNotesStore()
  const { open } = useNoteDialog()
  const card = useTemplateRef("card")

  // The note's sliders and the values set on this device, for the calculations anywhere in it
  provideSliders(() => props.note.id, () => contentTexts(props.note))

  // A plain listener: a click handler on v-card would make it a link, with a ripple over text being selected
  useEventListener(() => unrefElement(card), "click", (event: MouseEvent) => {
    const target = event.target as Element | null
    // Controls (the checkboxes included) do their own thing, and ticking by the entry text stays
    if (appStore.openWithEditOnly || target?.closest("a, button, input, textarea, [role=button], .checklist-preview__text--tickable")) {
      return
    }

    // A click that ends a text selection is for copying
    if (!globalThis.getSelection()?.toString()) {
      open(props.note.id)
    }
  })

  // A tick box in the text, made in the stored note, which can be newer than what the card shows
  function tick(place: number) {
    const before = props.note.text ?? ""
    const after = toggleTick(before, place)
    void notesStore.updateNote(props.note.id, note => note.text === null ? undefined : { text: rebaseEdit(before, after, note.text) })
  }

  // A touch in content that is scrolled down scrolls it back up: the page's pull to sync mustn't see it
  function onContentTouch(event: TouchEvent) {
    if ((event.currentTarget as HTMLElement).scrollTop > 0) {
      event.stopPropagation()
    }
  }

  const empty = computed(() => isNoteEmpty(props.note))
  // The title, a marker or the Edit button
  const header = computed(() => props.note.title.trim() !== "" || props.note.pinned || props.note.sharing !== null || appStore.openWithEditOnly)
</script>

<style scoped>
  /* Every card of the card view has the height the grid sets, and its content scrolls */
  .note-card {
    height: var(--card-height);
  }

  .note-card--full {
    height: auto;
  }

  /* Vuetify's titles don't shrink: a long one would be cut, and push the pin out of the card */
  .note-card__title {
    flex-shrink: 1;
    font-size: 1.05rem;
    line-height: 1.4;
    overflow-wrap: anywhere;
  }

  /* The space below is a margin, because the first line that is cut off would show in a padding */
  .note-card:not(.note-card--full) .note-card__title {
    display: -webkit-box;
    margin-bottom: 0.5rem;
    -webkit-box-orient: vertical;
    -webkit-line-clamp: 3;
    overflow: hidden;
    padding-bottom: 0;
  }

  .note-card--compact .note-card__title {
    font-size: 0.95rem;
    padding-top: 6px;
  }

  .note-card.note-card--compact .note-card__title {
    -webkit-line-clamp: 1;
    margin-bottom: 0;
  }

  .note-card--compact .note-card__content {
    font-size: 0.875rem;
  }

  .note-card--clickable {
    cursor: pointer;
  }

  .note-card__content {
    flex: 0 1 auto;
    min-height: 0;
    overflow-y: auto;
    scrollbar-width: thin;
  }

  /* Touch screens draw an overlay bar only while scrolling, so a card that scrolls wouldn't show it. Chromium ignores these rules while scrollbar-width is set. */
  @media (pointer: coarse) {
    .note-card__content {
      scrollbar-width: auto;
    }

    .note-card__content::-webkit-scrollbar {
      width: 4px;
    }

    .note-card__content::-webkit-scrollbar-thumb {
      background-color: rgba(var(--v-theme-on-surface), 0.35);
      border-radius: 2px;
    }
  }

  .note-card--full .note-card__content {
    overflow: visible;
  }

  .note-card__text {
    overflow-wrap: anywhere;
    white-space: pre-wrap;
  }

  .note-card__from {
    flex: none;
    font-size: 0.875rem;
  }

  .note-card__marker {
    color: rgba(var(--v-theme-on-surface), var(--v-medium-emphasis-opacity));
    flex: none;
    height: 44px;
    width: 24px;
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
  "move": "Move",
  "pinned": "Pinned",
  "sharing": {
    "People": "Shared with others",
    "Public": "Anyone with the link can read it"
  }
}
</i18n>

<i18n lang="json" locale="hu">
{
  "edit": "Szerkesztés",
  "empty": "Üres jegyzet",
  "move": "Áthelyezés",
  "pinned": "Kitűzve",
  "sharing": {
    "People": "Megosztva másokkal",
    "Public": "Bárki elolvashatja, akinek megvan a linkje"
  }
}
</i18n>
