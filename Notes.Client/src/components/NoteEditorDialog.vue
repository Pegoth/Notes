<template>
  <!-- The route opens and closes it, so Vuetify mustn't cancel Back to close it itself -->
  <v-dialog
    :close-on-back="false"
    :fullscreen="xs"
    max-width="800"
    :model-value="model !== undefined"
    scrollable
    @update:model-value="value => !value && close()"
  >
    <v-card
      v-if="model"
      ref="editorCard"
      class="note-editor"
      :class="{ 'shared-note': sharedBy, 'shared-note--ended': sharedBy?.ended }"
      @compositionend="composing = false"
      @compositionstart="composing = true"
    >
      <!-- The tint of a received note is on the whole card -->
      <v-toolbar :color="sharedBy ? 'transparent' : 'surface'" density="comfortable" :extended="xs">
        <!-- New notes of both types start in the title -->
        <v-text-field
          ref="titleField"
          :autofocus="isNew"
          class="note-editor__title note-text ms-4"
          hide-details
          :maxlength="MAX_TITLE_LENGTH"
          :model-value="model.title"
          :placeholder="t('title')"
          :readonly="readOnly"
          single-line
          variant="plain"
          @keydown="onTitleKeydown"
          @update:model-value="setTitle"
        />

        <template #append>
          <v-select
            v-if="!xs"
            class="note-editor__group mx-2"
            density="compact"
            hide-details
            :items="groupItems"
            :model-value="model.groupId ?? NO_GROUP"
            prepend-inner-icon="mdi-folder-outline"
            variant="underlined"
            @update:model-value="setGroup"
          />

          <v-menu v-if="!readOnly">
            <template #activator="{ props: menuProps }">
              <Tooltip location="bottom" :text="t('type')">
                <template #activator="{ props: tooltipProps }">
                  <!-- Set apart from Delete on wider screens (the pin button sits in between once the note is saved) -->
                  <v-btn
                    :aria-label="t('type')"
                    :class="{ 'me-sm-4': !noteId }"
                    :icon="typeIcons[model.type]"
                    v-bind="mergeProps(menuProps, tooltipProps ?? {})"
                  />
                </template>
              </Tooltip>
            </template>

            <v-list density="compact">
              <v-list-item
                v-for="type in noteTypes"
                :key="type"
                :active="model.type === type"
                :prepend-icon="typeIcons[type]"
                :title="t(`types.${type}`)"
                @click="setType(type)"
              />
            </v-list>
          </v-menu>

          <!-- On phones it is beside the group: here it would take the title's place -->
          <ShareButton v-if="canShare && !xs" :note-id="noteId!" :sharing="record?.sharing ?? null" />

          <Tooltip v-if="noteId" location="bottom" :text="model.pinned ? t('unpin') : t('pin')">
            <template #activator="{ props: tooltipProps }">
              <v-btn
                :aria-label="model.pinned ? t('unpin') : t('pin')"
                :aria-pressed="model.pinned"
                class="me-sm-4"
                :icon="model.pinned ? 'mdi-pin' : 'mdi-pin-outline'"
                v-bind="tooltipProps"
                @click="togglePinned"
              />
            </template>
          </Tooltip>

          <ConfirmDialog v-if="noteId" :title="t('deleteTitle')" @confirm="remove">
            <template #activator="{ props: confirmProps }">
              <Tooltip location="bottom" :text="t('delete')">
                <template #activator="{ props: tooltipProps }">
                  <v-btn :aria-label="t('delete')" icon="mdi-delete-outline" v-bind="mergeProps(confirmProps, tooltipProps ?? {})" />
                </template>
              </Tooltip>
            </template>

            {{ deleteMessage }}
          </ConfirmDialog>

          <Tooltip location="bottom" :text="t('close')">
            <template #activator="{ props: tooltipProps }">
              <v-btn
                :aria-label="t('close')"
                class="note-editor__close"
                icon="mdi-close"
                v-bind="tooltipProps"
                @click="close"
              />
            </template>
          </Tooltip>
        </template>

        <template v-if="xs" #extension>
          <v-select
            class="mx-4"
            density="compact"
            hide-details
            :items="groupItems"
            :model-value="model.groupId ?? NO_GROUP"
            prepend-inner-icon="mdi-folder-outline"
            variant="underlined"
            @update:model-value="setGroup"
          />

          <ShareButton v-if="canShare" class="me-1" :note-id="noteId!" :sharing="record?.sharing ?? null" />
        </template>
      </v-toolbar>

      <SharedNoteBar v-if="sharedBy && noteId" :note-id="noteId" :shared-by="sharedBy" />

      <NoteFormatBar
        v-if="!readOnly"
        v-model:preview="preview"
        :movable="movable"
        @format="applyFormat"
        @indent="applyIndent"
        @link="openLinkDialog"
        @slider="openSliderDialog"
        @table="openTable"
      />

      <v-divider />

      <!-- The format bar acts on the text field that had the focus last -->
      <v-card-text class="note-editor__body" @focusin="onBodyFocus">
        <div v-if="formatted" class="note-editor__formatted">
          <div v-if="model.type === 'Text'" class="note-editor__preview"><FormattedText :text="model.text ?? ''" :tickable="!readOnly" @tick="tick" /></div>

          <ChecklistPreview
            v-else
            :items="model.items ?? []"
            :movable="movable"
            :note-id="noteId"
            :readonly="readOnly"
            @drag="dragging = $event"
          />

          <div v-if="isNoteEmpty({ ...model, title: '' })" class="text-medium-emphasis font-italic">{{ t("previewEmpty") }}</div>
        </div>

        <NoteTextEditor
          v-else-if="model.type === 'Text'"
          :key="opened"
          ref="bodyField"
          v-model:grids="grids"
          :max-length="MAX_TEXT_LENGTH"
          :placeholder="t('text')"
          :text="model.text ?? ''"
          @leave="leaveBody"
          @update:text="setText"
        />

        <ChecklistEditor
          v-else
          ref="checklistEditor"
          :items="model.items ?? []"
          @drag="dragging = $event"
          @focus-title="focusTitle"
          @toggled="moveToggled"
          @update:items="setItems"
        />
      </v-card-text>
    </v-card>

    <GroupNameDialog v-model="groupDialog" @save="addGroup" />

    <LinkDialog
      v-model="linkDialog"
      :existing="linkInitial.existing"
      :initial-address="linkInitial.address"
      :initial-text="linkInitial.text"
      @remove="removeLinkTags"
      @save="saveLink"
    />

    <SliderDialog v-model="sliderDialog" :initial-label="sliderLabel" :used-names="sliderNames" @insert="insertSlider" />

    <TableDialog
      v-model="tableDialog"
      :existing="tableInitial.existing"
      :initial="tableInitial.text"
      :max-length="tableInitial.maxLength"
      @remove="removeTable"
      @save="saveTable"
    />
  </v-dialog>
</template>

<script setup lang="ts">
  import type { ChecklistItemData, NoteType } from "@/models/api.ts"
  import type { NoteFields } from "@/sync/merge.ts"
  import type { FormatEdit } from "@/utils/formatEdit.ts"
  import { unrefElement, until } from "@vueuse/core"
  import { mergeProps } from "vue"
  import { useDisplay } from "vuetify/framework"
  import { NEW_NOTE, useNoteDialog } from "@/composables/useNoteDialog.ts"
  import { provideSliders } from "@/composables/useSliders.ts"
  import { useTicking } from "@/composables/useTicking.ts"
  import { isReadOnly, type NoteRecord } from "@/db/database.ts"
  import { addAlert } from "@/services/alert.ts"
  import { useAppStore } from "@/stores/app.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { useSyncStore } from "@/stores/sync.ts"
  import { mergeChecklist } from "@/sync/checklistMerge.ts"
  import { MAX_TITLE_LENGTH } from "@/sync/merge.ts"
  import { holdCaret } from "@/utils/caret.ts"
  import { itemsEqual, MAX_ITEM_TEXT_LENGTH, reuseItems } from "@/utils/checklistTree.ts"
  import { applyEdit, canHoldLink, editedLength, findLink, indentLines, insertLine, insertLink, removeLines, removeLink, toggleFormat } from "@/utils/formatEdit.ts"
  import { contentTexts, convertContent, emptyContent, isNoteEmpty, MAX_TEXT_LENGTH } from "@/utils/noteContent.ts"
  import { findTableTarget, firstCellStart } from "@/utils/tableEdit.ts"
  import { findSliders, type FormatCommand, toggleTick } from "@/utils/textFormat.ts"
  import { rebaseEdit } from "@/utils/textRebase.ts"

  // The fields the editor changes
  type EditorModel = Pick<NoteFields, "type" | "title" | "text" | "items" | "groupId" | "pinned">

  /**
   * The bookkeeping of one opened note. Writes still running when another note opens keep working on their own session.
   */
  interface Session {
    // Undefined for a new note until it is saved
    id?: string
    // The new note is being saved
    creating?: Promise<string | undefined>
    // Opened from the "new" query
    isNew: boolean
    // The note was created by this session, so it is discarded if it ends up empty
    createdHere: boolean
    // The record was seen in the database, so its disappearance means it was deleted
    seen: boolean
    deleted: boolean
    // Writes that haven't finished
    pending: number
    // The record's localVersion after the editor's last write; older versions are stale reads
    lastOwnVersion: number
  }

  const props = defineProps<{
    // The group of new notes
    groupId?: string
  }>()

  // Select values besides the group ids, which are UUIDs (null isn't a selectable value)
  const NO_GROUP = ""
  const NEW_GROUP = "new"
  // How long the editor waits for a note to appear after syncing for it (ms)
  const NOTE_WAIT = 1000
  // Changes from elsewhere show once nothing was typed for this long (ms), or longer while a word is being composed: phone keyboards keep the last word open
  const IDLE_AFTER = 1000
  const COMPOSED_AFTER = 3000
  // A dropped entry is saved first (ms), so its new place shows together with the changes that waited for the drag
  const DROPPED_AFTER = 100
  const noteTypes: NoteType[] = ["Text", "Checklist"]
  const typeIcons: Record<NoteType, string> = { Text: "mdi-note-text-outline", Checklist: "mdi-checkbox-marked-outline" }

  const { t } = useI18n()
  const { xs } = useDisplay()
  const appStore = useAppStore()
  const notesStore = useNotesStore()
  const syncStore = useSyncStore()
  const { noteQuery, newType, close: closeDialog, replace, addBackEntry } = useNoteDialog()
  const { moveLater } = useTicking()

  // Counts the notes, so each gets a text editor of its own, with its own Undo
  const opened = ref(0)
  // What the editor shows; undefined while closed
  const model = ref<EditorModel>()
  // The open note's id; undefined for a new note that isn't saved yet
  const noteId = ref<string>()
  const isNew = ref(false)
  // The tables of the open note were switched to text
  const tablesAsText = ref(false)
  const grids = computed({
    get: () => appStore.tableEditor === "inline" && !tablesAsText.value,
    set: value => {
      tablesAsText.value = !value
    }
  })

  // Kept for the next time the note is opened; a new note has no id until it is saved
  watch([noteId, tablesAsText], ([id, isText]) => {
    if (id !== undefined && isText !== appStore.tablesAsText.includes(id)) {
      const others = appStore.tablesAsText.filter(other => other !== id && notesStore.notes.some(note => note.id === other && !note.deleted))
      appStore.tablesAsText = isText ? [...others, id] : others
    }
  })

  const groupDialog = ref(false)
  const titleField = useTemplateRef("titleField")
  const bodyField = useTemplateRef("bodyField")
  const checklistEditor = useTemplateRef("checklistEditor")
  // A ref on a button inside a Tooltip's activator slot is never set, so the Close button is found by its class
  const editorCard = useTemplateRef("editorCard")
  // Opening waits until a missing Back entry has been added
  const started = ref(false)
  // The formatted note is shown instead of the text fields; every note opens in edit mode
  const preview = ref(false)
  // On phones a checklist's preview also moves its entries: the editor has no drag handles there (ChecklistRow), where they would take width and start the back gesture
  const movable = computed(() => xs.value && model.value?.type === "Checklist" && !readOnly.value)
  // The text field the format bar acts on: the text or a checklist entry, whichever had the focus last
  let formatTarget: HTMLTextAreaElement | undefined
  // The link dialog, with what it starts from and the selection it is for
  const linkDialog = ref(false)
  const linkInitial = ref<{ existing: boolean, address: string, text?: string }>({ existing: false, address: "" })
  let linkTarget: { textarea: HTMLTextAreaElement, start: number, end: number } | undefined

  // The slider creator, with the label it starts from, the names the note's sliders have, and where the slider goes
  const sliderDialog = ref(false)
  const sliderLabel = ref("")
  const sliderNames = ref<ReadonlySet<string>>(new Set())
  let sliderTarget: { textarea: HTMLTextAreaElement, start: number, end: number } | undefined

  // The table dialog, with what it starts from and the lines it is for
  const tableDialog = ref(false)
  const tableInitial = ref({ existing: false, text: "", maxLength: 0 })
  let tableTarget: { textarea: HTMLTextAreaElement, start: number, end: number } | undefined
  let session: Session | undefined
  let closeRequestedAt = 0
  // What puts off showing the changes from elsewhere: something was done here just now, a word is being composed, or a checklist entry is being dragged
  let activeAt = 0
  let composing = false
  const dragging = ref(false)
  let showTimer: ReturnType<typeof setTimeout> | undefined
  // The missing note the editor synced for, so it gives up after one sync
  let syncedFor: string | undefined

  const record = computed(() => noteId.value === undefined ? undefined : notesStore.notes.find(note => note.id === noteId.value))

  // Who a received note is from. While it is read-only, only its content is shown; the group and the pin are the user's own
  const sharedBy = computed(() => record.value?.sharedBy ?? undefined)
  const readOnly = computed(() => record.value !== undefined && isReadOnly(record.value))
  const formatted = computed(() => preview.value || readOnly.value)
  // Only the user's own notes
  const canShare = computed(() => noteId.value !== undefined && !sharedBy.value)
  const deleteMessage = computed(() => {
    if (sharedBy.value && !sharedBy.value.ended) {
      return t("deleteReceived", { name: sharedBy.value.userName })
    }

    return record.value?.sharing ? t("deleteShared") : t("deleteMessage")
  })

  // The preview's sliders share their values with the note's card
  provideSliders(noteId, () => model.value ? contentTexts(model.value) : [])

  const groupItems = computed(() => [
    { title: t("noGroup"), value: NO_GROUP },
    ...notesStore.liveGroups.map(group => ({ title: group.name, value: group.id })),
    { title: t("newGroup"), value: NEW_GROUP }
  ])

  // The model is reactive: its checklist is unwrapped, so the result can be stored
  function fieldsOf(note: EditorModel): EditorModel {
    return { type: note.type, title: note.title, text: note.text, items: toRaw(note.items), groupId: note.groupId, pinned: note.pinned }
  }

  // #region Opening and closing
  void addBackEntry().finally(() => {
    started.value = true
  })

  watch([noteQuery, () => notesStore.loaded, started], follow, { immediate: true })

  // Opens the note in the query, after ending the previous one
  function follow() {
    if (!started.value) {
      return
    }

    const query = noteQuery.value
    const current = session
    // Already open: the same note, or the new note before it got its id
    if (current && query !== undefined && (query === current.id || (query === NEW_NOTE && current.isNew && current.id === undefined))) {
      return
    }

    if (query !== undefined && query !== NEW_NOTE && !notesStore.loaded) {
      // The local data hasn't been read yet
      return
    }

    end()
    closeRequestedAt = 0

    if (query === NEW_NOTE) {
      const fields: EditorModel = { ...emptyContent(newType.value), title: "", groupId: props.groupId ?? null, pinned: false }
      begin({ isNew: true, createdHere: false, seen: false, deleted: false, pending: 0, lastOwnVersion: 0 }, fields)
      return
    }

    if (query === undefined) {
      return
    }

    const note = notesStore.notes.find(n => n.id === query)
    if (!note || note.deleted) {
      // A link or a widget can name a note this device hasn't pulled yet
      if (syncedFor !== query) {
        syncedFor = query
        void followAfterSync(query)
        return
      }

      addAlert({ type: "warning", message: t("notFound") })
      close()
      return
    }

    syncStore.hold(note.id)
    begin({ id: note.id, isNew: false, createdHere: false, seen: true, deleted: false, pending: 0, lastOwnVersion: note.localVersion }, note)
  }

  // Syncs once, then looks for the note again
  async function followAfterSync(id: string) {
    await syncStore.syncNow()
    // The store follows the database a moment after the sync
    await until(() => notesStore.notes.some(note => note.id === id && !note.deleted)).toBe(true, { timeout: NOTE_WAIT })
    if (noteQuery.value === id) {
      follow()
    }
  }

  function begin(next: Session, fields: EditorModel) {
    session = next
    opened.value++
    noteId.value = next.id
    isNew.value = next.isNew
    tablesAsText.value = next.id !== undefined && appStore.tablesAsText.includes(next.id)
    model.value = fieldsOf(fields)
    preview.value = false
    formatTarget = undefined
    activeAt = 0
    composing = false
    dragging.value = false
  }

  // Ends the open session: a new note left empty is discarded, and a server version that waited for it is merged
  function end() {
    const ended = session
    clearTimeout(showTimer)
    session = undefined
    noteId.value = undefined
    model.value = undefined
    if (ended) {
      void finish(ended)
    }
  }

  async function finish(ended: Session) {
    const id = ended.id ?? await ended.creating
    if (id === undefined) {
      return
    }

    if (ended.createdHere && !ended.deleted) {
      // The stored note decides: another device may have filled it in
      await notesStore.deleteNote(id, isNoteEmpty)
    }

    await syncStore.release(id)
  }

  function close() {
    // The dialog, a delete and the record watcher can all ask at once; only one Back is wanted
    if (Date.now() - closeRequestedAt < 1000) {
      return
    }

    closeRequestedAt = Date.now()
    closeDialog()
  }

  onBeforeUnmount(end)
  // #endregion

  // #region Changes from elsewhere
  // Another device, another tab or the preview changed the note. What was typed here meanwhile is in the stored note too (setText, setItems), so it can always be
  // shown as it is; only the moment is chosen, so nothing moves under someone who types.
  watch(record, show)
  // These work on places in the shown text, or on the shown entries. Afterwards the text gets its focus back first.
  watch([dragging, linkDialog, sliderDialog, tableDialog], () => {
    activeAt = Date.now()
    clearTimeout(showTimer)
    showTimer = setTimeout(show, DROPPED_AFTER)
  })
  // The list that was dragged in is gone
  watch([formatted, () => model.value?.type], () => {
    dragging.value = false
  })

  // Shows what differs in the stored note, or waits until that doesn't disturb
  async function show() {
    clearTimeout(showTimer)
    const current = session
    const fields = model.value
    if (!current || !fields || current.id === undefined || current.id !== noteId.value) {
      return
    }

    const note = record.value
    if (!note || note.deleted) {
      if (current.seen && !current.deleted) {
        current.deleted = true
        // Without the local data the user is being logged out
        if (notesStore.loaded) {
          addAlert({ type: "info", message: t("deletedElsewhere") })
        }
        close()
      }
      return
    }

    current.seen = true
    // The editor's own changes come with the record of its last write
    if (current.pending > 0 || note.localVersion < current.lastOwnVersion) {
      return
    }

    const changes = changesOf(note, fields)
    if (!changes || dragging.value || linkDialog.value || sliderDialog.value || tableDialog.value) {
      return
    }

    const wait = activeAt + (composing && !readOnly.value ? COMPOSED_AFTER : (formatted.value ? 0 : IDLE_AFTER)) - Date.now()
    if (wait > 0) {
      showTimer = setTimeout(show, wait)
      return
    }

    const card = unrefElement(editorCard) as HTMLElement | null | undefined
    const restoreCaret = card ? holdCaret(card) : undefined
    Object.assign(fields, changes)
    await nextTick()
    restoreCaret?.()
  }

  // The fields of the stored note that the editor shows differently
  function changesOf(note: NoteRecord, fields: EditorModel): Partial<EditorModel> | undefined {
    const changes: Partial<EditorModel> = {}
    for (const key of ["type", "title", "text", "groupId", "pinned"] as const) {
      if (note[key] !== fields[key]) {
        Object.assign(changes, { [key]: note[key] })
      }
    }

    const items = toRaw(fields.items)
    if (!itemsEqual(note.items, items)) {
      changes.items = note.items && items ? reuseItems(items, note.items) : note.items
    }

    return Object.keys(changes).length > 0 ? changes : undefined
  }
  // #endregion

  // #region Editing
  // Saves a field change: a field-level read-modify-write of the record, never a put of the editor's state
  async function write(current: Session, changes: (note: NoteRecord) => Partial<EditorModel>): Promise<Partial<EditorModel> | undefined> {
    current.pending++
    try {
      const id = current.id ?? await current.creating
      if (id === undefined) {
        return undefined
      }

      let written: Partial<EditorModel> | undefined
      let version = 0
      const changed = await notesStore.updateNote(id, note => {
        written = changes(note)
        version = note.localVersion + 1
        return written
      })
      // The note became read-only meanwhile, or is gone: what is stored shows instead
      if (!changed) {
        return undefined
      }

      current.lastOwnVersion = version
      return written
    } finally {
      current.pending--
      void show()
    }
  }

  // A new note is saved at its first non-empty input
  function create(current: Session, fields: EditorModel) {
    const values = fieldsOf(fields)
    current.pending++
    current.creating = notesStore.addNote(values)
      .then(id => {
        current.id = id
        current.createdHere = true
        current.lastOwnVersion = 1
        if (session === current) {
          noteId.value = id
          syncStore.hold(id)
          void replace(id)
        }

        return id as string | undefined
      })
      .catch((error: unknown) => {
        console.error(error)
        return undefined
      })
      .finally(() => {
        current.pending--
      })
  }

  // Shows a change and saves it. `stored` makes the same change in the stored note, which can hold more than the editor shows.
  function setFields(changes: Partial<EditorModel>, stored: (note: NoteRecord) => Partial<EditorModel> = () => changes) {
    const current = session
    const fields = model.value
    if (!current || !fields) {
      return
    }

    activeAt = Date.now()
    Object.assign(fields, changes)
    if (current.id === undefined && !current.creating) {
      if (!isNoteEmpty(fields)) {
        create(current, fields)
      }
      return
    }

    void write(current, stored)
  }

  function setTitle(title: string) {
    setFields({ title })
  }

  // The edit is made again in the stored text, so it never takes back what another device wrote and the editor doesn't show yet. When that device has just
  // converted the note, the one who goes on typing keeps their type.
  function setText(text: string) {
    const before = model.value?.text ?? ""
    setFields({ text }, note => {
      const stored = convertContent(note, "Text")
      const rebased = stored ? rebaseEdit(before, text, stored.text ?? "") : text
      // Too long together: what is stored stays, and shows once the typing pauses
      return rebased.length > MAX_TEXT_LENGTH ? {} : { type: "Text", text: rebased, items: null }
    })
  }

  // A tick box in the preview
  function tick(place: number) {
    setText(toggleTick(model.value?.text ?? "", place))
  }

  // ChecklistEditor hands over a new tree for every change. It is merged with the stored one like the versions of two devices.
  function setItems(items: ChecklistItemData[]) {
    const before = toRaw(model.value?.items) ?? []
    setFields({ items }, note => {
      const stored = convertContent(note, "Checklist")
      if (!stored || itemsEqual(stored.items, before)) {
        return { type: "Checklist", text: null, items }
      }

      const merged = mergeChecklist(before, items, stored.items ?? [])
      return merged.ok ? { type: "Checklist", text: null, items: merged.items } : {}
    })
  }

  // A ticked entry moves in the stored note after a while, and shows here like a change from elsewhere: not while someone types or drags
  async function moveToggled(id: string) {
    const note = session?.id ?? await session?.creating
    if (note !== undefined) {
      moveLater(note, id)
    }
  }

  // Keeps the note's key, so it keeps its place relative to the other notes
  function togglePinned() {
    if (model.value) {
      setFields({ pinned: !model.value.pinned })
    }
  }

  // Tab and Shift+Tab without Ctrl, Alt or Meta, which belong to the browser and the system
  function tabDirection(event: KeyboardEvent) {
    if (event.key !== "Tab" || event.ctrlKey || event.altKey || event.metaKey || event.isComposing) {
      return undefined
    }

    return event.shiftKey ? "back" : "forward"
  }

  // Takes over a Tab: the dialog's focus trap listens on the document and ignores defaultPrevented, so it would move the focus again
  function claimTab(event: KeyboardEvent) {
    event.preventDefault()
    event.stopPropagation()
  }

  // Tab goes from the title to the body, past the toolbar buttons; Shift+Tab to the Close button, so the toolbar stays reachable by keyboard. In preview there is no body to go to.
  function onTitleKeydown(event: KeyboardEvent) {
    const direction = tabDirection(event)
    if (!direction || (direction === "forward" && formatted.value)) {
      return
    }

    claimTab(event)
    if (direction === "back") {
      unrefElement(editorCard)?.querySelector<HTMLElement>(".note-editor__close")?.focus()
    } else if (model.value?.type === "Text") {
      bodyField.value?.focus()
    } else {
      checklistEditor.value?.focusFirst()
    }
  }

  // Shift+Tab goes from the text back to the title
  function leaveBody(event: KeyboardEvent) {
    claimTab(event)
    focusTitle()
  }

  function focusTitle() {
    titleField.value?.focus()
  }

  function onBodyFocus(event: FocusEvent) {
    if (event.target instanceof HTMLTextAreaElement) {
      formatTarget = event.target
    }
  }

  // The text field the format bar's buttons act on: the one that had the focus last. Before the first focus, a text note's buttons work on its text,
  // where the caret starts; a checklist has no entry to choose yet.
  function formatTextarea(): HTMLTextAreaElement | undefined {
    if (!model.value || formatted.value) {
      return undefined
    }

    if (formatTarget?.isConnected) {
      return formatTarget
    }

    // Beside a table it isn't clear which text is meant once a cell was left
    return model.value.type === "Text" && !(formatTarget && bodyField.value?.hasTables()) ? bodyField.value?.firstField() : undefined
  }

  // Whether the field is a cell of a table, which is one line: sliders and indents need lines of their own
  const isCell = (textarea: HTMLTextAreaElement) => textarea.closest(".table-grid") !== null

  // How long the text the format bar works on can get
  const maxLength = computed(() => model.value?.type === "Text" ? MAX_TEXT_LENGTH : MAX_ITEM_TEXT_LENGTH)

  // Makes a format bar's edit, unless the text would get too long
  function applyFormatEdit(textarea: HTMLTextAreaElement, edit: FormatEdit) {
    // With tables the text is in several fields
    const rest = model.value?.type === "Text" ? (model.value.text ?? "").length - textarea.value.length : 0
    if (rest + editedLength(textarea.value, edit) > maxLength.value) {
      addAlert({ type: "warning", message: t("formatTooLong") })
      return
    }

    applyEdit(textarea, edit)
  }

  // A format button: wraps the selection of the text field that had the focus last in the tags, or takes them off
  function applyFormat(command: FormatCommand, value?: string) {
    const textarea = formatTextarea()
    // Nothing to do, for example a format inside code, whose tags would be text
    const edit = textarea && toggleFormat(textarea.value, textarea.selectionStart, textarea.selectionEnd, command, value, isCell(textarea))
    if (textarea && edit) {
      applyFormatEdit(textarea, edit)
    }
  }

  // An indent button: moves the lines of the selection, or the checklist entry that had the focus last with everything below it
  function applyIndent(direction: "in" | "out") {
    const textarea = formatTextarea()
    if (!textarea || isCell(textarea)) {
      return
    }

    if (model.value?.type === "Checklist") {
      checklistEditor.value?.indentEntry(textarea, direction)
      return
    }

    const edit = indentLines(textarea.value, textarea.selectionStart, textarea.selectionEnd, direction)
    if (edit) {
      applyFormatEdit(textarea, edit)
    }
  }

  // The link button: opens the link dialog for the link at the caret, or for a new one with the selection as its text
  function openLinkDialog() {
    const textarea = formatTextarea()
    if (!textarea) {
      return
    }

    const { value } = textarea
    let { selectionStart: start, selectionEnd: end } = textarea
    const link = findLink(value, start, end)
    if (link) {
      start = link.from
      end = link.to
      linkInitial.value = { existing: true, address: link.address, text: link.text }
    } else {
      // The spaces around the selection stay outside the link
      const selected = value.slice(start, end)
      start += selected.length - selected.trimStart().length
      end = Math.max(start, end - (selected.length - selected.trimEnd().length))
      if (!canHoldLink(value, start, end)) {
        return
      }

      linkInitial.value = { existing: false, address: "", text: selected.trim() }
    }

    linkTarget = { textarea, start, end }
    linkDialog.value = true
  }

  // The text field and the selection the link dialog was opened for; undefined when the field is gone
  function takeLinkTarget() {
    const target = linkTarget
    linkTarget = undefined
    if (!target?.textarea.isConnected || formatted.value) {
      return undefined
    }

    const { textarea } = target
    const end = Math.min(target.end, textarea.value.length)
    return { textarea, start: Math.min(target.start, end), end }
  }

  function saveLink(address: string, text: string) {
    const target = takeLinkTarget()
    const edit = target && insertLink(target.textarea.value, target.start, target.end, address, text)
    if (edit) {
      applyFormatEdit(target.textarea, edit)
    }
  }

  function removeLinkTags() {
    const target = takeLinkTarget()
    const link = target && findLink(target.textarea.value, target.start, target.end)
    if (link) {
      applyFormatEdit(target.textarea, removeLink(link))
    }
  }

  // The slider button: opens the slider creator where a slider can go, with the selection as its label when it is on one line
  function openSliderDialog() {
    const textarea = formatTextarea()
    if (!model.value || !textarea || isCell(textarea) || !insertLine(textarea.value, textarea.selectionStart, textarea.selectionEnd, "")) {
      return
    }

    const { selectionStart: start, selectionEnd: end } = textarea
    const selected = textarea.value.slice(start, end)
    sliderTarget = { textarea, start, end }
    sliderLabel.value = selected.includes("\n") ? "" : selected.trim()
    sliderNames.value = new Set(findSliders(contentTexts(model.value)).keys())
    sliderDialog.value = true
  }

  // The new slider takes the selection's place when the selection became its label; otherwise it goes after the selection
  function insertSlider(tag: string) {
    const target = sliderTarget
    sliderTarget = undefined
    if (!target?.textarea.isConnected || formatted.value) {
      return
    }

    const { textarea } = target
    const end = Math.min(target.end, textarea.value.length)
    const start = sliderLabel.value ? Math.min(target.start, end) : end
    const edit = insertLine(textarea.value, start, end, tag)
    if (edit) {
      applyFormatEdit(textarea, edit)
    }
  }

  // The table button: opens the table at the caret, or a new one in place of the selected lines. In a text with grids it is one at once, and in a table the button
  // switches all of the note between grids and text. Without a table editor it only puts the text of a new one in, with the caret in its first cell.
  function openTable() {
    const textarea = formatTextarea()
    if (!textarea) {
      return
    }

    if (model.value?.type === "Text" && appStore.tableEditor === "inline") {
      void bodyField.value?.toggleTable(textarea)
      return
    }

    const target = findTableTarget(textarea.value, textarea.selectionStart, textarea.selectionEnd)
    if (appStore.tableEditor === "off") {
      const edit = target && !target.existing && insertLine(textarea.value, target.start, target.end, target.text)
      if (edit) {
        const caret = edit.from + firstCellStart(edit.insert)
        applyFormatEdit(textarea, { ...edit, selectionStart: caret, selectionEnd: caret })
      }

      return
    }

    if (target) {
      const { text, ...range } = target
      tableTarget = { textarea, ...range }
      tableInitial.value = { existing: target.existing, text, maxLength: maxLength.value - textarea.value.length + range.end - range.start }
      tableDialog.value = true
    }
  }

  function takeTableTarget() {
    const target = tableTarget
    tableTarget = undefined
    return target?.textarea.isConnected && !formatted.value ? target : undefined
  }

  function saveTable(text: string) {
    const target = takeTableTarget()
    const edit = target && target.textarea.value.slice(target.start, target.end) !== text && insertLine(target.textarea.value, target.start, target.end, text)
    if (edit) {
      applyFormatEdit(target.textarea, edit)
    }
  }

  // With one of the line breaks around it
  function removeTable() {
    const target = takeTableTarget()
    if (target) {
      applyFormatEdit(target.textarea, removeLines(target.textarea.value, target.start, target.end))
    }
  }

  function setGroup(value: string) {
    if (value === NEW_GROUP) {
      groupDialog.value = true
      return
    }

    setFields({ groupId: value === NO_GROUP ? null : value })
  }

  async function addGroup(name: string) {
    const id = await notesStore.addGroup(name)
    setFields({ groupId: id })
  }

  async function setType(type: NoteType) {
    const current = session
    const fields = model.value
    if (!current || !fields || fields.type === type) {
      return
    }

    // Checked on what the editor shows; the stored content is converted inside the write
    const converted = convertContent(fields, type)
    if (!converted) {
      addAlert({ type: "warning", message: t("tooLong") })
      return
    }

    if (current.id === undefined && !current.creating) {
      Object.assign(fields, converted)
      return
    }

    const written = await write(current, note => convertContent(note, type) ?? {})
    if (written && session === current) {
      Object.assign(fields, written)
    }
  }

  async function remove() {
    const current = session
    if (!current) {
      return
    }

    const id = current.id ?? await current.creating
    current.deleted = true
    if (id !== undefined) {
      await notesStore.deleteNote(id)
    }

    close()
  }
  // #endregion
</script>

<style scoped>
  /* On phones the content starts where the title does */
  @media (max-width: 599.98px) {
    .note-editor__body {
      padding-inline: 16px;
    }
  }

  .note-editor__title :deep(input) {
    font-size: 1.25rem;
  }

  /* On phones the buttons leave little room for the title, so it is as large as on the cards */
  @media (max-width: 599.98px) {
    .note-editor__title :deep(input) {
      font-size: 1.05rem;
    }
  }

  .note-editor__group {
    max-width: 200px;
    min-width: 160px;
  }

  .note-editor__preview {
    overflow-wrap: anywhere;
    padding-block: 6px;
    white-space: pre-wrap;
  }

  /* The preview has room to show code as typed: its long lines scroll sideways instead of wrapping */
  .note-editor__formatted :deep(.code-block__lines) {
    overflow-wrap: normal;
    overflow-x: auto;
    white-space: pre;
  }
</style>

<i18n lang="json" locale="en">
{
  "title": "Title",
  "text": "Note",
  "type": "Type",
  "types": {
    "Text": "Text",
    "Checklist": "Checklist"
  },
  "noGroup": "No group",
  "pin": "Pin",
  "unpin": "Unpin",
  "newGroup": "New group…",
  "deleteTitle": "Delete note",
  "deleteMessage": "Delete this note?",
  "deleteReceived": "Delete this note? {name} keeps theirs, and is told that you deleted yours. You won't get further changes.",
  "deleteShared": "Delete this note? Whoever you shared it with keeps theirs, and is asked whether to adopt or delete it.",
  "tooLong": "This note is too long to convert.",
  "formatTooLong": "The text would be too long with this change.",
  "previewEmpty": "Nothing to show yet.",
  "notFound": "This note doesn't exist any more.",
  "deletedElsewhere": "This note was deleted elsewhere."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Cím",
  "text": "Jegyzet",
  "type": "Típus",
  "types": {
    "Text": "Szöveg",
    "Checklist": "Teendőlista"
  },
  "noGroup": "Nincs csoport",
  "pin": "Kitűzés",
  "unpin": "Kitűzés megszüntetése",
  "newGroup": "Új csoport…",
  "deleteTitle": "Jegyzet törlése",
  "deleteMessage": "Törli ezt a jegyzetet?",
  "deleteReceived": "Törli ezt a jegyzetet? {name} megtartja a sajátját, és értesítést kap arról, hogy Ön törölte. A további módosítások nem jutnak el Önhöz.",
  "deleteShared": "Törli ezt a jegyzetet? Akikkel megosztotta, megtartják a sajátjukat, és eldönthetik, hogy véglegesen megtartják vagy törlik.",
  "tooLong": "Ez a jegyzet túl hosszú az átalakításhoz.",
  "formatTooLong": "Ezzel a módosítással túl hosszú lenne a szöveg.",
  "previewEmpty": "Még nincs mit megjeleníteni.",
  "notFound": "Ez a jegyzet már nem létezik.",
  "deletedElsewhere": "Ezt a jegyzetet máshol törölték."
}
</i18n>
