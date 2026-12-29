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
        <v-alert v-if="conflict" type="warning" variant="tonal">{{ t("conflict") }}</v-alert>

        <template v-else>
          <p>{{ explanation }}</p>

          <!-- Only the parts that would change -->
          <div v-if="options.length > 0 || notesToReturn.length > 0" class="my-2">
            <v-checkbox
              v-for="option in options"
              :key="option.part"
              class="history-restore__option"
              density="compact"
              :disabled="option.blocked !== undefined"
              :hide-details="option.blocked === undefined"
              :label="option.label"
              :messages="option.blocked ? t(`blocked.${option.blocked}`) : undefined"
              :model-value="picked.has(option.part)"
              @update:model-value="value => pick(option.part, value === true)"
            />

            <v-checkbox
              v-if="notesToReturn.length > 0"
              v-model="returnNotes"
              density="compact"
              hide-details
              :label="t('returnNotes', notesToReturn.length)"
            />
          </div>

          <!-- What the note will be: the note now, with what the action adds and removes -->
          <v-card v-if="preview" class="mt-4" variant="outlined">
            <v-card-title class="history-restore__title text-wrap" :class="{ 'note-text': shown.type !== 'group' }">
              <v-icon v-if="shown.type === 'group'" class="me-1" icon="mdi-folder-outline" size="small" />

              <template v-if="preview.title.some(segment => segment.text.trim() !== '')"><span
                v-for="(segment, index) in preview.title"
                :key="index"
                :class="`history-restore__word--${segment.kind}`"
              >{{ segment.text }}</span></template>

              <span v-else class="text-medium-emphasis font-italic">{{ t("untitled") }}</span>
            </v-card-title>

            <div v-if="preview.parts.length > 0" class="px-4 pb-4">
              <HistoryDiff fold :parts="preview.parts" />
            </div>
          </v-card>
        </template>
      </v-card-text>

      <v-card-actions>
        <v-spacer />
        <v-btn :text="t('cancel')" variant="plain" @click="visible = false" />

        <v-btn
          v-if="conflict"
          color="primary"
          prepend-icon="mdi-restore"
          :text="t('restoreInstead')"
          variant="tonal"
          @click="request = { ...shown, mode: 'restore' }"
        />

        <v-btn
          v-else
          color="primary"
          :disabled="!isDeleted && picked.size === 0"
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
  import type { RestoreMode } from "@/components/HistoryCard.vue"
  import type { GroupChange, GroupState, NoteChange, NoteState } from "@/utils/historyState.ts"
</script>

<script setup lang="ts">
  import { isReadOnly, type NoteRecord } from "@/db/database.ts"
  import { addAlert } from "@/services/alert.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import {
    type GroupPart,
    type NotePart,
    planGroupRestore,
    planGroupUndo,
    planNoteRestore,
    planNoteUndo,
    withGroupParts,
    withNoteParts
  } from "@/utils/historyRestore.ts"
  import { groupState, noteState } from "@/utils/historyState.ts"
  import { diffNote, diffWords, type NoteDiff } from "@/utils/noteDiff.ts"

  /**
   * What the dialog does with a change: undo it, or restore how things were right after it (for a delete, before it).
   */
  export type RestoreRequest = {
    mode: RestoreMode
    // The revision of the delete that bringing something back is based on, and the place in the order it had
    revision: number
    sortKey: string
  } & ({ type: "note", change: NoteChange } | {
    type: "group"
    change: GroupChange
    // The notes that were in it when it was deleted
    noteIds: readonly string[]
  })

  const props = defineProps<{
    // The names of the groups, deleted ones included
    groupNames: ReadonlyMap<string, string>
  }>()

  const request = defineModel<RestoreRequest | null>({ required: true })

  const { t } = useI18n()
  const notesStore = useNotesStore()
  const saving = ref(false)

  // The last request stays shown while the dialog closes, so its content doesn't vanish during the transition
  const last = shallowRef<RestoreRequest>()
  const shown = computed(() => request.value ?? last.value)

  const visible = computed({
    get: () => request.value !== null,
    set: value => {
      if (!value) {
        request.value = null
      }
    }
  })

  // #region Parts
  // Everything is picked until the user unticks it
  const unticked = ref(new Set<NotePart | GroupPart>())
  const returnNotes = ref(true)
  watch(request, value => {
    if (value) {
      last.value = value
      unticked.value = new Set()
      returnNotes.value = true
    }
  }, { immediate: true })

  function pick(part: NotePart | GroupPart, value: boolean) {
    const next = new Set(unticked.value)
    if (value) {
      next.delete(part)
    } else {
      next.add(part)
    }

    unticked.value = next
  }

  function pickedOf<P extends NotePart | GroupPart>(plan: { options: { part: P, blocked?: string }[] }): Set<P> {
    return new Set(plan.options.filter(option => option.blocked === undefined && !unticked.value.has(option.part)).map(option => option.part))
  }
  // #endregion

  const liveGroupIds = computed(() => new Set(notesStore.liveGroups.map(group => group.id)))

  // The note or group as it is now, while it isn't deleted
  const note = computed(() => {
    const value = shown.value
    return value?.type === "note" ? notesStore.liveNotes.find(candidate => candidate.id === value.change.noteId) : undefined
  })
  const group = computed(() => {
    const value = shown.value
    return value?.type === "group" ? notesStore.liveGroups.find(candidate => candidate.id === value.change.groupId) : undefined
  })
  const isDeleted = computed(() => !note.value && !group.value)

  const notePlan = computed(() => {
    if (shown.value?.type !== "note") {
      return undefined
    }

    const { mode, change: { before, after } } = shown.value
    const now = note.value ? noteState(note.value) : null
    const readOnly = note.value !== undefined && isReadOnly(note.value)
    return mode === "undo" && before && after && now
      ? planNoteUndo(before, after, now, liveGroupIds.value, readOnly)
      : planNoteRestore(now, (after ?? before)!, liveGroupIds.value, readOnly)
  })
  const groupPlan = computed(() => {
    if (shown.value?.type !== "group") {
      return undefined
    }

    const { mode, change: { before, after } } = shown.value
    const now = group.value ? groupState(group.value) : null
    return mode === "undo" && before && after && now ? planGroupUndo(before, after, now) : planGroupRestore(now, (after ?? before)!)
  })

  const picked = computed<ReadonlySet<NotePart | GroupPart>>(() => pickedOf(notePlan.value ?? groupPlan.value ?? { options: [] }))
  const noteResult = computed(() => notePlan.value && withNoteParts(notePlan.value.from, notePlan.value.to, pickedOf(notePlan.value)))
  const groupResult = computed(() => groupPlan.value && withGroupParts(groupPlan.value.from, groupPlan.value.to, pickedOf(groupPlan.value)))

  // The notes of a deleted group that can go back into it: those that are still there, and in no other group
  const notesToReturn = computed<NoteRecord[]>(() => {
    if (shown.value?.type !== "group" || group.value) {
      return []
    }

    const ids = new Set(shown.value.noteIds)
    return notesStore.liveNotes.filter(candidate => candidate.groupId === null && ids.has(candidate.id))
  })

  // Nothing of the change can be undone any more
  const conflict = computed(() => {
    const plan = notePlan.value ?? groupPlan.value
    return shown.value?.mode === "undo" && !!plan && plan.options.length > 0 && plan.options.every(option => option.blocked === "changedLater")
  })

  const options = computed(() => {
    if (notePlan.value) {
      const { from, to } = notePlan.value
      return notePlan.value.options.map(option => ({ ...option, label: noteLabel(option.part, from, to) }))
    }

    if (groupPlan.value) {
      const { from, to } = groupPlan.value
      return groupPlan.value.options.map(option => ({ ...option, label: groupLabel(option.part, from, to) }))
    }

    return []
  })

  // What the note or group is now, against what it will be
  const preview = computed<NoteDiff | undefined>(() => {
    if (noteResult.value) {
      return diffNote(note.value ? noteState(note.value) : null, noteResult.value)
    }

    if (groupResult.value) {
      return { title: diffWords(group.value?.name ?? groupResult.value.name, groupResult.value.name), parts: [] }
    }

    return undefined
  })

  // #region Texts
  function nameOf(groupId: string | null) {
    return groupId === null ? t("noGroup") : props.groupNames.get(groupId) ?? t("unknownGroup")
  }

  function fromTo(part: string, from: string, to: string) {
    return isDeleted.value ? `${t(`parts.${part}`)}: ${to}` : `${t(`parts.${part}`)}: ${from} → ${to}`
  }

  function noteLabel(part: NotePart, from: NoteState, to: NoteState) {
    switch (part) {
      case "pin": {
        return fromTo(part, t(`pinned.${from.pinned}`), t(`pinned.${to.pinned}`))
      }
      case "group": {
        return fromTo(part, nameOf(from.groupId), nameOf(to.groupId))
      }
      case "body": {
        // Undoing keeps the later edits of the rest of it
        return shown.value?.mode === "undo" ? t("parts.body") : t("parts.wholeBody")
      }
      default: {
        return t("parts.title")
      }
    }
  }

  function groupLabel(part: GroupPart, from: GroupState, to: GroupState) {
    return part === "name" ? t("parts.name") : fromTo(part, t(`hidden.${from.hiddenFromHome}`), t(`hidden.${to.hiddenFromHome}`))
  }

  const title = computed(() => {
    if (isDeleted.value) {
      return t(`deletedTitle.${shown.value?.type}`)
    }

    return shown.value?.mode === "undo" ? t("undoTitle") : t("restoreTitle")
  })

  const explanation = computed(() => {
    if (isDeleted.value) {
      return t(`explainDeleted.${shown.value?.type}`)
    }

    if (options.value.length === 0) {
      return t("explainUnchanged")
    }

    return shown.value?.mode === "undo" ? t("explainUndo") : t("explainRestore")
  })
  // #endregion

  async function apply() {
    if (!request.value) {
      return
    }

    const { mode, revision, sortKey } = request.value
    saving.value = true
    try {
      if (request.value.type === "note" && noteResult.value) {
        const { noteId } = request.value.change
        const { sortKey: _, ...fields } = noteResult.value
        // Only the picked parts are written, so an edit that another tab made meanwhile stays
        await (note.value
          ? notesStore.updateNote(noteId, current => withNoteParts(noteState(current), noteResult.value!, new Set(picked.value as ReadonlySet<NotePart>)))
          : notesStore.restoreNote(noteId, revision, { ...fields, sortKey }))
      } else if (request.value.type === "group" && groupResult.value) {
        const { groupId } = request.value.change
        const { sortKey: _, ...fields } = groupResult.value
        await (group.value
          ? notesStore.updateGroup(groupId, fields)
          : notesStore.restoreGroup(groupId, revision, { ...fields, sortKey }, returnNotes.value ? notesToReturn.value.map(candidate => candidate.id) : []))
      }

      addAlert({ type: "success", message: mode === "undo" ? t("undone") : t(`restored.${request.value.type}`) })
      request.value = null
    } finally {
      saving.value = false
    }
  }
</script>

<style scoped>
  /* The reason lines up with the label */
  .history-restore__option :deep(.v-input__details) {
    padding-inline-start: 28px;
  }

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
  "deletedTitle": {
    "note": "Restore note",
    "group": "Restore group"
  },
  "explainUndo": "Only what this change did is undone; later edits stay. What should be undone?",
  "explainRestore": "What should go back to how it was after this change? Later edits of it are lost.",
  "explainDeleted": {
    "note": "The note comes back as it was:",
    "group": "The group comes back as it was:"
  },
  "explainUnchanged": "It already looks like this.",
  "conflict": "This change can't be undone on its own: later edits changed the same parts. You can restore how it was after this change instead.",
  "blocked": {
    "changedLater": "A later edit changed this too, so it can't be undone on its own.",
    "groupGone": "This group no longer exists.",
    "readOnly": "This note is shared with you as read only."
  },
  "parts": {
    "title": "Title",
    "body": "Body",
    "wholeBody": "Body (all of it)",
    "pin": "Pin",
    "group": "Group",
    "name": "Name",
    "hidden": "Home page"
  },
  "pinned": {
    "true": "pinned",
    "false": "not pinned"
  },
  "hidden": {
    "true": "hidden",
    "false": "shown"
  },
  "returnNotes": "Put its note back | Put its {n} notes back",
  "noGroup": "No group",
  "unknownGroup": "Deleted group",
  "restoreInstead": "Restore this version",
  "undo": "Undo",
  "restore": "Restore",
  "untitled": "Untitled",
  "undone": "The change was undone.",
  "restored": {
    "note": "The note was restored.",
    "group": "The group was restored."
  }
}
</i18n>

<i18n lang="json" locale="hu">
{
  "undoTitle": "A változás visszavonása",
  "restoreTitle": "A változat visszaállítása",
  "deletedTitle": {
    "note": "A jegyzet visszaállítása",
    "group": "A csoport visszaállítása"
  },
  "explainUndo": "Csak ennek a változásnak a hatása vész el, a későbbi szerkesztések megmaradnak. Mi legyen visszavonva?",
  "explainRestore": "Mi kerüljön vissza a változás utáni állapotába? Ezek későbbi szerkesztései elvesznek.",
  "explainDeleted": {
    "note": "A jegyzet visszakerül ebben az állapotban:",
    "group": "A csoport visszakerül ebben az állapotban:"
  },
  "explainUnchanged": "Már most is így néz ki.",
  "conflict": "Ez a változás nem vonható vissza önmagában: a későbbi szerkesztések ugyanazokat a részeket változtatták meg. Helyette visszaállíthatja a változás utáni állapotot.",
  "blocked": {
    "changedLater": "Ezt egy későbbi szerkesztés is megváltoztatta, ezért nem vonható vissza önmagában.",
    "groupGone": "Ez a csoport már nem létezik.",
    "readOnly": "Ezt a jegyzetet csak olvasásra osztották meg Önnel."
  },
  "parts": {
    "title": "Cím",
    "body": "Tartalom",
    "wholeBody": "Tartalom (az egész)",
    "pin": "Kitűzés",
    "group": "Csoport",
    "name": "Név",
    "hidden": "Kezdőlap"
  },
  "pinned": {
    "true": "kitűzve",
    "false": "nincs kitűzve"
  },
  "hidden": {
    "true": "elrejtve",
    "false": "megjelenik"
  },
  "returnNotes": "A jegyzete kerüljön vissza bele | A(z) {n} jegyzete kerüljön vissza bele",
  "noGroup": "Nincs csoport",
  "unknownGroup": "Törölt csoport",
  "restoreInstead": "A változat visszaállítása",
  "undo": "Visszavonás",
  "restore": "Visszaállítás",
  "untitled": "Névtelen",
  "undone": "A változás visszavonva.",
  "restored": {
    "note": "A jegyzet visszaállítva.",
    "group": "A csoport visszaállítva."
  }
}
</i18n>
