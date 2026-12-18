<template>
  <v-dialog v-model="visible" max-width="100%" scrollable width="720px">
    <v-card v-if="shown">
      <v-toolbar>
        <template #title>{{ title }}</template>

        <template #append>
          <v-btn :aria-label="t('close')" flat icon="mdi-close" @click="visible = false" />
        </template>
      </v-toolbar>

      <v-card-text>
        <p v-if="result" class="mb-4">{{ explanation }}</p>

        <!-- What the note will be: the note now, with what the action adds and removes -->
        <v-card v-if="result" class="history-restore__preview" variant="outlined">
          <v-card-title class="history-restore__title text-wrap">
            <template v-if="diff!.title.some(segment => segment.text.trim() !== '')"><span
              v-for="(segment, index) in diff!.title"
              :key="index"
              :class="`history-restore__word--${segment.kind}`"
            >{{ segment.text }}</span></template>

            <span v-else class="text-medium-emphasis font-italic">{{ t("untitled") }}</span>
          </v-card-title>

          <div class="px-4 pb-4">
            <HistoryDiff fold :parts="diff!.parts" />
          </div>
        </v-card>

        <v-alert v-else type="warning" variant="tonal">{{ t("conflict") }}</v-alert>
      </v-card-text>

      <v-card-actions>
        <v-spacer />
        <v-btn :text="t('cancel')" variant="plain" @click="visible = false" />

        <v-btn
          v-if="!result"
          color="primary"
          prepend-icon="mdi-restore"
          :text="t('restoreInstead')"
          variant="tonal"
          @click="request = { ...shown, mode: 'restore' }"
        />

        <v-btn
          v-else
          color="primary"
          :disabled="unchanged"
          :loading="saving"
          :prepend-icon="shown.mode === 'undo' ? 'mdi-undo' : 'mdi-restore'"
          :text="shown.mode === 'undo' ? t('undo') : t('restore')"
          variant="tonal"
          @click="apply"
        />
      </v-card-actions>
    </v-card>
  </v-dialog>
</template>

<script lang="ts">
  import type { HistoryRecord } from "@/db/database.ts"
  import type { NoteChange } from "@/utils/historyState.ts"
</script>

<script setup lang="ts">
  import { addAlert } from "@/services/alert.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { undoChange } from "@/utils/historyRestore.ts"
  import { snapshotOf } from "@/utils/historyState.ts"
  import { contentEqual, diffNote } from "@/utils/noteDiff.ts"

  /**
   * What the dialog does: undo the change, or restore the note as it was right after it (for a delete, as it was before).
   */
  export interface RestoreRequest {
    change: NoteChange
    mode: "undo" | "restore"
    // The note's latest version: a deleted note comes back with its placement, based on the delete's revision
    latest: HistoryRecord | undefined
  }

  const request = defineModel<RestoreRequest | null>({ required: true })

  const { t } = useI18n()
  const notesStore = useNotesStore()
  const saving = ref(false)

  // The last request stays shown while the dialog closes, so its content doesn't vanish during the transition
  const last = shallowRef<RestoreRequest>()
  watch(request, value => {
    if (value) {
      last.value = value
    }
  }, { immediate: true })
  const shown = computed(() => request.value ?? last.value)

  const visible = computed({
    get: () => request.value !== null,
    set: value => {
      if (!value) {
        request.value = null
      }
    }
  })

  const note = computed(() => {
    const record = shown.value && notesStore.notes.find(candidate => candidate.id === shown.value!.change.noteId)
    return record && !record.deleted ? record : undefined
  })
  const now = computed(() => note.value ? snapshotOf(note.value) : null)

  // Undefined when undoing conflicts with later edits
  const result = computed(() => {
    if (!shown.value) {
      return undefined
    }

    const { change, mode } = shown.value
    if (mode === "restore") {
      return change.kind === "Deleted" ? change.before ?? undefined : change.after ?? undefined
    }

    return change.before && change.after && now.value ? undoChange(change.before, change.after, now.value) : undefined
  })

  const diff = computed(() => result.value ? diffNote(now.value, result.value) : undefined)
  const unchanged = computed(() => !!result.value && !!now.value && contentEqual(result.value, now.value))

  const title = computed(() => {
    if (!now.value) {
      return t("restoreNoteTitle")
    }

    return shown.value?.mode === "undo" ? t("undoTitle") : t("restoreTitle")
  })

  const explanation = computed(() => {
    if (!shown.value) {
      return ""
    }

    if (!now.value) {
      return t("explainUndelete")
    }

    if (unchanged.value) {
      return t("explainUnchanged")
    }

    return shown.value.mode === "undo" ? t("explainUndo") : t("explainRestore")
  })

  async function apply() {
    if (!request.value || !result.value) {
      return
    }

    const { change, latest } = request.value
    const content = { type: result.value.type, title: result.value.title, text: result.value.text ?? null, items: result.value.items ?? null }
    saving.value = true
    try {
      if (note.value) {
        await notesStore.updateNote(change.noteId, content)
      } else {
        // The group it was in, if that still exists
        const groupId = latest?.groupId && notesStore.liveGroups.some(group => group.id === latest.groupId) ? latest.groupId : null
        await notesStore.restoreNote(change.noteId, latest?.revision ?? 0, { ...content, groupId, sortKey: latest?.sortKey ?? "a", pinned: latest?.pinned ?? false })
      }

      addAlert({ type: "success", message: request.value.mode === "undo" ? t("undone") : t("restored") })
      request.value = null
    } finally {
      saving.value = false
    }
  }
</script>

<style scoped>
  .history-restore__title {
    font-size: 1.05rem;
    line-height: 1.4;
    overflow-wrap: anywhere;
  }

  .history-restore__word--added {
    background-color: rgba(var(--v-theme-success), 0.32);
  }

  .history-restore__word--removed {
    background-color: rgba(var(--v-theme-error), 0.32);
    text-decoration: line-through;
  }
</style>

<i18n lang="json" locale="en">
{
  "undoTitle": "Undo this change",
  "restoreTitle": "Restore this version",
  "restoreNoteTitle": "Restore note",
  "explainUndo": "Only what this change did is undone; later edits stay. This is how the note will look:",
  "explainRestore": "The note goes back to how it was after this change, and later edits are lost. This is how the note will look:",
  "explainUndelete": "The note comes back as it was:",
  "explainUnchanged": "The note already looks like this.",
  "conflict": "This change can't be undone on its own: later edits changed the same text. You can restore the note as it was after this change instead.",
  "restoreInstead": "Restore this version",
  "undo": "Undo",
  "restore": "Restore",
  "untitled": "Untitled",
  "undone": "The change was undone.",
  "restored": "The note was restored."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "undoTitle": "A változás visszavonása",
  "restoreTitle": "A változat visszaállítása",
  "restoreNoteTitle": "A jegyzet visszaállítása",
  "explainUndo": "Csak ennek a változásnak a hatása vész el, a későbbi szerkesztések megmaradnak. Így fog kinézni a jegyzet:",
  "explainRestore": "A jegyzet visszakerül a változás utáni állapotába, a későbbi szerkesztések elvesznek. Így fog kinézni a jegyzet:",
  "explainUndelete": "A jegyzet visszakerül ebben az állapotban:",
  "explainUnchanged": "A jegyzet már most is így néz ki.",
  "conflict": "Ez a változás nem vonható vissza önmagában: a későbbi szerkesztések ugyanazt a szöveget változtatták meg. Helyette visszaállíthatja a jegyzetet a változás utáni állapotába.",
  "restoreInstead": "A változat visszaállítása",
  "undo": "Visszavonás",
  "restore": "Visszaállítás",
  "untitled": "Névtelen",
  "undone": "A változás visszavonva.",
  "restored": "A jegyzet visszaállítva."
}
</i18n>
