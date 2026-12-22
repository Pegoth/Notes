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
    <v-card v-if="model" ref="editorCard" class="note-editor">
      <v-toolbar color="surface" density="comfortable" :extended="xs">
        <!-- New notes of both types start in the title -->
        <v-text-field
          ref="titleField"
          :autofocus="isNew"
          class="note-editor__title ms-4"
          hide-details
          :maxlength="MAX_TITLE_LENGTH"
          :model-value="model.title"
          :placeholder="t('title')"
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

          <v-menu>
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

            {{ t("deleteMessage") }}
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
        </template>
      </v-toolbar>

      <NoteFormatBar
        v-model:preview="preview"
        :movable="movable"
        @format="applyFormat"
        @link="openLinkDialog"
        @slider="openSliderDialog"
      />

      <v-divider />

      <!-- The format bar acts on the text field that had the focus last -->
      <v-card-text class="note-editor__body" @focusin="onBodyFocus">
        <div v-if="preview" class="note-editor__formatted">
          <div v-if="model.type === 'Text'" class="note-editor__preview"><FormattedText :text="model.text ?? ''" /></div>
          <ChecklistPreview v-else :items="model.items ?? []" :movable="movable" :note-id="noteId ?? ''" />

          <div v-if="isNoteEmpty({ ...model, title: '' })" class="text-medium-emphasis font-italic">{{ t("previewEmpty") }}</div>
        </div>

        <v-textarea
          v-else-if="model.type === 'Text'"
          ref="bodyField"
          auto-grow
          hide-details
          :maxlength="MAX_TEXT_LENGTH"
          :model-value="model.text ?? ''"
          :placeholder="t('text')"
          rows="8"
          variant="plain"
          @keydown="onBodyKeydown"
          @update:model-value="setText"
        />

        <ChecklistEditor
          v-else
          ref="checklistEditor"
          :items="model.items ?? []"
          @focus-title="focusTitle"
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
  </v-dialog>
</template>

<script setup lang="ts">
  import type { NoteRecord } from "@/db/database.ts"
  import type { ChecklistItemData, NoteType } from "@/models/api.ts"
  import type { NoteFields } from "@/sync/merge.ts"
  import type { FormatEdit } from "@/utils/formatEdit.ts"
  import { unrefElement, until } from "@vueuse/core"
  import { mergeProps } from "vue"
  import { useDisplay } from "vuetify/framework"
  import { NEW_NOTE, useNoteDialog } from "@/composables/useNoteDialog.ts"
  import { provideSliders } from "@/composables/useSliders.ts"
  import { addAlert } from "@/services/alert.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { useSyncStore } from "@/stores/sync.ts"
  import { MAX_TITLE_LENGTH } from "@/sync/merge.ts"
  import { itemsEqual, MAX_ITEM_TEXT_LENGTH } from "@/utils/checklistTree.ts"
  import { applyEdit, canHoldLink, editedLength, findLink, insertLine, insertLink, removeLink, toggleFormat } from "@/utils/formatEdit.ts"
  import { contentTexts, convertContent, emptyContent, isNoteEmpty, MAX_TEXT_LENGTH } from "@/utils/noteContent.ts"
  import { findSliders, type FormatCommand } from "@/utils/textFormat.ts"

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
    // The fields as the editor last wrote or loaded them
    synced: EditorModel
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
  const noteTypes: NoteType[] = ["Text", "Checklist"]
  const typeIcons: Record<NoteType, string> = { Text: "mdi-note-text-outline", Checklist: "mdi-checkbox-marked-outline" }

  const { t } = useI18n()
  const { xs } = useDisplay()
  const notesStore = useNotesStore()
  const syncStore = useSyncStore()
  const { noteQuery, newType, close: closeDialog, replace, addBackEntry } = useNoteDialog()

  // What the editor shows; undefined while closed
  const model = ref<EditorModel>()
  // The open note's id; undefined for a new note that isn't saved yet
  const noteId = ref<string>()
  const isNew = ref(false)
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
  const movable = computed(() => xs.value && model.value?.type === "Checklist")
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
  let session: Session | undefined
  let closeRequestedAt = 0
  // The missing note the editor synced for, so it gives up after one sync
  let syncedFor: string | undefined

  const record = computed(() => noteId.value === undefined ? undefined : notesStore.notes.find(note => note.id === noteId.value))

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
      begin({ isNew: true, createdHere: false, seen: false, deleted: false, synced: fieldsOf(fields), pending: 0, lastOwnVersion: 0 })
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
    begin({ id: note.id, isNew: false, createdHere: false, seen: true, deleted: false, synced: fieldsOf(note), pending: 0, lastOwnVersion: note.localVersion })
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

  function begin(next: Session) {
    session = next
    noteId.value = next.id
    isNew.value = next.isNew
    model.value = fieldsOf(next.synced)
    preview.value = false
    formatTarget = undefined
  }

  // Ends the open session: a new note left empty is discarded, and server changes kept while it was open are merged
  function end() {
    const ended = session
    const fields = model.value
    session = undefined
    noteId.value = undefined
    model.value = undefined
    if (!ended || !fields) {
      return
    }

    void finish(ended, fields)
  }

  async function finish(ended: Session, fields: EditorModel) {
    const id = ended.id ?? await ended.creating
    if (id === undefined) {
      return
    }

    if (ended.createdHere && !ended.deleted && isNoteEmpty(fields)) {
      await notesStore.deleteNote(id)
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
  // Another tab or the sync engine changed the note: show the changed fields. The editor's own writes are recognized by their version.
  watch(record, note => {
    const current = session
    const fields = model.value
    if (!current || !fields || current.id === undefined || current.id !== noteId.value) {
      return
    }

    if (!note || note.deleted) {
      if (current.seen && !current.deleted) {
        close()
      }
      return
    }

    current.seen = true
    if (current.pending > 0 || note.localVersion < current.lastOwnVersion) {
      return
    }

    const { synced } = current
    for (const key of ["type", "title", "text", "groupId", "pinned"] as const) {
      if (note[key] !== synced[key]) {
        Object.assign(synced, { [key]: note[key] })
        Object.assign(fields, { [key]: note[key] })
      }
    }

    if (!itemsEqual(note.items, synced.items)) {
      synced.items = note.items
      fields.items = note.items
    }
  })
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
      await notesStore.updateNote(id, note => {
        written = changes(note)
        current.lastOwnVersion = note.localVersion + 1
        Object.assign(current.synced, written)
        return written
      })
      return written
    } finally {
      current.pending--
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
        current.synced = values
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

  function setFields(changes: Partial<EditorModel>) {
    const current = session
    const fields = model.value
    if (!current || !fields) {
      return
    }

    Object.assign(fields, changes)
    if (current.id === undefined && !current.creating) {
      if (!isNoteEmpty(fields)) {
        create(current, fields)
      }
      return
    }

    void write(current, () => changes)
  }

  function setTitle(title: string) {
    setFields({ title })
  }

  function setText(text: string) {
    setFields({ text })
  }

  // ChecklistEditor hands over a new tree for every change
  function setItems(items: ChecklistItemData[]) {
    setFields({ items })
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
    if (!direction || (direction === "forward" && preview.value)) {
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
  function onBodyKeydown(event: KeyboardEvent) {
    if (tabDirection(event) === "back") {
      claimTab(event)
      focusTitle()
    }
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
    if (!model.value || preview.value) {
      return undefined
    }

    return formatTarget?.isConnected
      ? formatTarget
      : (model.value.type === "Text" ? unrefElement(bodyField)?.querySelector("textarea") ?? undefined : undefined)
  }

  // Makes a format bar's edit, unless the text would get too long
  function applyFormatEdit(textarea: HTMLTextAreaElement, edit: FormatEdit) {
    if (editedLength(textarea.value, edit) > (model.value?.type === "Text" ? MAX_TEXT_LENGTH : MAX_ITEM_TEXT_LENGTH)) {
      addAlert({ type: "warning", message: t("formatTooLong") })
      return
    }

    applyEdit(textarea, edit)
  }

  // A format button: wraps the selection of the text field that had the focus last in the tags, or takes them off
  function applyFormat(command: FormatCommand, value?: string) {
    const textarea = formatTextarea()
    // Nothing to do, for example a format inside code, whose tags would be text
    const edit = textarea && toggleFormat(textarea.value, textarea.selectionStart, textarea.selectionEnd, command, value)
    if (textarea && edit) {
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
    if (!target?.textarea.isConnected || preview.value) {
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
    if (!model.value || !textarea || !insertLine(textarea.value, textarea.selectionStart, textarea.selectionEnd, "")) {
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
    if (!target?.textarea.isConnected || preview.value) {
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
  "tooLong": "This note is too long to convert.",
  "formatTooLong": "The text would be too long with the format tags.",
  "previewEmpty": "Nothing to show yet.",
  "notFound": "This note doesn't exist any more."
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
  "tooLong": "Ez a jegyzet túl hosszú az átalakításhoz.",
  "formatTooLong": "A formázó címkékkel túl hosszú lenne a szöveg.",
  "previewEmpty": "Még nincs mit megjeleníteni.",
  "notFound": "Ez a jegyzet már nem létezik."
}
</i18n>
