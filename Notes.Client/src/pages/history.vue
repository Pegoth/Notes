<template>
  <PageTitle :title="t('pages./history')" />

  <div class="page">
    <template v-if="keys.length > 0">
      <div class="pt-2">
        <HistoryTimeline v-model="selectedKey" :item-of="timelineItem" :keys="keys" />

        <!-- What the selected dot is: the device, the time and how much it changed -->
        <div class="d-flex align-center flex-wrap ga-2 px-4 pb-2 text-body-medium">
          <span class="history-page__swatch" :class="{ 'history-page__swatch--hollow': !selected }" :style="selected ? { backgroundColor: colorOf(selected) } : undefined" />
          <span class="font-weight-medium">{{ selected ? deviceOf(selected) : t("unsynced") }}</span>
          <span v-if="selected" class="text-medium-emphasis">{{ timeOf(selected) }}</span>
          <span class="text-medium-emphasis">{{ countText }}</span>
        </div>
      </div>

      <v-divider />

      <div ref="scroll" class="history-page__scroll flex-grow-1">
        <div class="history-grid pa-2" :class="{ 'history-grid--continuous': appStore.notesView === 'continuous' }" :style="cardSize">
          <HistoryGroupCard
            v-for="change in changes.groups"
            :key="change.groupId"
            :actions="actionsOf(change, liveGroupIds.has(change.groupId))"
            :change="change"
            :full="appStore.notesView === 'continuous'"
            @restore="openGroupRestore"
          />

          <HistoryChangeCard
            v-for="change in changes.notes"
            :key="change.noteId"
            :actions="actionsOf(change, liveNoteIds.has(change.noteId))"
            :change="change"
            :full="appStore.notesView === 'continuous'"
            :group-names="groupNames"
            @restore="openNoteRestore"
          />
        </div>
      </div>
    </template>

    <v-empty-state v-else-if="versions !== undefined" icon="mdi-history" :text="t('empty')" />

    <HistoryRestoreDialog v-model="restoreRequest" :group-names="groupNames" />
  </div>
</template>

<script setup lang="ts">
  import type { RestoreMode } from "@/components/HistoryCard.vue"
  import type { RestoreRequest } from "@/components/HistoryRestoreDialog.vue"
  import type { TimelineItem } from "@/components/HistoryTimeline.vue"
  import { currentDatabase, type VersionRecord } from "@/db/database.ts"
  import { useLiveQuery, useLiveQueryFor } from "@/db/useLiveQuery.ts"
  import { useAppStore } from "@/stores/app.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { cardSizeStyle } from "@/utils/cardSize.ts"
  import { type Changes, type GroupChange, isRemovedWithGroup, type NoteChange, unsyncedChanges, versionChanges } from "@/utils/historyState.ts"
  import { describeUserAgent } from "@/utils/userAgent.ts"

  // Device colours, in the order devices first appear; readable on both themes and apart from the diff's green and red
  const DEVICE_COLORS = ["#1e88e5", "#8e24aa", "#f4511e", "#00897b", "#d81b60", "#3949ab", "#6d4c41", "#00acc1"]
  // The dot of the edits not synced yet
  const UNSYNCED_KEY = "unsynced"

  const { t, d, locale } = useI18n()
  const appStore = useAppStore()
  const notesStore = useNotesStore()
  const db = currentDatabase()
  // The note cards' width, and their height as the most
  const cardSize = computed(() => cardSizeStyle(appStore.cardWidth, appStore.cardHeight))

  // Only the versions: what one of them changed is read when it is selected
  const versions = useLiveQuery<VersionRecord[] | undefined>(() => db.versions.orderBy("id").filter(version => version.noteCount + version.groupCount > 0).toArray(), undefined)
  const versionsByKey = computed(() => new Map((versions.value ?? []).map(version => [String(version.id), version])))
  const unsynced = computed(() => unsyncedChanges(notesStore.groups, notesStore.notes))
  const keys = computed(() => {
    if (versions.value === undefined) {
      return []
    }

    const hasUnsynced = unsynced.value.groups.length + unsynced.value.notes.length > 0
    return hasUnsynced ? [...versionsByKey.value.keys(), UNSYNCED_KEY] : [...versionsByKey.value.keys()]
  })

  // #region Selection
  // The newest dot stays selected as new ones arrive, until another one is picked
  const followNewest = ref(true)
  const pickedKey = ref<string>()
  const selectedKey = computed({
    get: () => {
      const isThere = pickedKey.value === UNSYNCED_KEY ? keys.value.at(-1) === UNSYNCED_KEY : versionsByKey.value.has(pickedKey.value ?? "")
      return followNewest.value || !isThere ? keys.value.at(-1) : pickedKey.value
    },
    set: key => {
      pickedKey.value = key
      followNewest.value = key === keys.value.at(-1)
    }
  })

  // Undefined for the edits not synced yet
  const selected = computed(() => versionsByKey.value.get(selectedKey.value ?? ""))

  // The last result stays until the next one is read, so the cards don't blink
  const selectedChanges = useLiveQueryFor<number | undefined, Changes>(() => selected.value?.id, async id => {
    if (id === undefined) {
      return { groups: [], notes: [] }
    }

    const [groups, notes] = await Promise.all([db.versionGroups.where("versionId").equals(id).toArray(), db.versionNotes.where("versionId").equals(id).toArray()])
    return versionChanges(groups, notes)
  }, { groups: [], notes: [] })
  const changes = computed(() => selectedKey.value === UNSYNCED_KEY ? unsynced.value : selectedChanges.value)

  const scroll = useTemplateRef("scroll")
  watch(selectedKey, () => scroll.value?.scrollTo({ top: 0 }))
  // #endregion

  // #region Labels
  // Asked for every dot, so each user agent is read once
  const agentNames = new Map<string, string | undefined>()
  function agentName(userAgent: string | null | undefined) {
    if (!userAgent) {
      return undefined
    }

    if (!agentNames.has(userAgent)) {
      agentNames.set(userAgent, describeUserAgent(userAgent))
    }

    return agentNames.get(userAgent)
  }

  // A change of a shared note by another user has their name: their device is none of this user's business
  function deviceOf(version: VersionRecord) {
    return version.authorName ?? version.deviceName ?? agentName(version.userAgent) ?? (version.sessionKind ? t(`kinds.${version.sessionKind}`) : t("unknownDevice"))
  }

  // Each device keeps its colour across the timeline
  const deviceColors = computed(() => {
    const colors = new Map<string, string>()
    for (const version of versions.value ?? []) {
      const device = deviceOf(version)
      if (!colors.has(device)) {
        colors.set(device, DEVICE_COLORS[colors.size % DEVICE_COLORS.length]!)
      }
    }

    return colors
  })

  function colorOf(version: VersionRecord) {
    return deviceColors.value.get(deviceOf(version))!
  }

  function timeOf(version: VersionRecord) {
    const start = new Date(version.createdAt)
    const end = new Date(version.updatedAt)
    const text = d(start, "shortDateTime")
    // Its end too, when it lasted a minute or more
    if (end.getTime() - start.getTime() < 60_000) {
      return text
    }

    return `${text} – ${start.toDateString() === end.toDateString() ? end.toLocaleTimeString(locale.value, { timeStyle: "short" }) : d(end, "shortDateTime")}`
  }

  function timelineItem(key: string): TimelineItem {
    const version = versionsByKey.value.get(key)
    return version
      ? { key, color: colorOf(version), label: `${deviceOf(version)}, ${timeOf(version)}`, day: new Date(version.createdAt).toLocaleDateString(locale.value, { month: "short", day: "numeric" }) }
      : { key, color: null, label: t("unsynced"), day: t("now") }
  }

  // Counts the notes listed on a group's card too
  const countText = computed(() => {
    const groups = selected.value?.groupCount ?? unsynced.value.groups.length
    const notes = selected.value?.noteCount ?? unsynced.value.notes.length + unsynced.value.groups.reduce((sum, change) => sum + change.notes.length, 0)
    return [notes > 0 ? t("notes", notes) : undefined, groups > 0 ? t("groups", groups) : undefined].filter(Boolean).join(", ")
  })

  // Groups that are gone keep the last name the history knows
  const lastGroupNames = useLiveQuery(async() => {
    const names = new Map<string, string>()
    await db.versionGroups.orderBy("id").each(({ groupId, before, after }) => {
      names.set(groupId, (after ?? before)!.name)
    })
    return names
  }, new Map<string, string>())
  const groupNames = computed<ReadonlyMap<string, string>>(() => new Map([...lastGroupNames.value, ...notesStore.liveGroups.map(group => [group.id, group.name] as const)]))
  // #endregion

  // #region Restore
  const restoreRequest = shallowRef<RestoreRequest | null>(null)
  const liveNoteIds = computed(() => new Set(notesStore.liveNotes.map(note => note.id)))
  const liveGroupIds = computed(() => new Set(notesStore.liveGroups.map(group => group.id)))

  /**
   * The buttons of a card. Something live can have an edit undone or a version restored; something deleted can be brought back, from its delete
   * or from any version. The edits not synced yet have none, except that what was deleted can be brought back.
   */
  function actionsOf(change: NoteChange | GroupChange, live: boolean): RestoreMode[] {
    if (change.kind === "Deleted") {
      return live ? [] : ["restore"]
    }

    if (selectedKey.value === UNSYNCED_KEY) {
      return []
    }

    return live && change.kind === "Edited" ? ["undo", "restore"] : ["restore"]
  }

  // What was deleted comes back to its place in the order, as an update of the server's tombstone
  async function openNoteRestore(change: NoteChange, mode: RestoreMode) {
    const deleted = (await db.versionNotes.where("noteId").equals(change.noteId).sortBy("id")).findLast(record => record.kind === "Deleted")
    const local = notesStore.notes.find(note => note.id === change.noteId)
    const sortKey = (local?.base ?? deleted?.before ?? change.before ?? change.after)!.sortKey
    restoreRequest.value = { type: "note", change, mode, revision: deleted?.revision ?? 0, sortKey }
  }

  async function openGroupRestore(change: GroupChange, mode: RestoreMode) {
    const deleted = (await db.versionGroups.where("groupId").equals(change.groupId).sortBy("id")).findLast(record => record.kind === "Deleted")
    const local = notesStore.groups.find(group => group.id === change.groupId)
    const sortKey = (local?.base ?? deleted?.before ?? change.before ?? change.after)!.sortKey

    // A delete that isn't synced yet knows its notes itself
    let noteIds = local?.removedNoteIds
    if (!noteIds) {
      const notes = deleted ? await db.versionNotes.where("versionId").equals(deleted.versionId).toArray() : []
      noteIds = notes.filter(note => isRemovedWithGroup(note, change.groupId)).map(note => note.noteId)
    }

    restoreRequest.value = { type: "group", change, mode, revision: deleted?.revision ?? 0, sortKey, noteIds }
  }
  // #endregion
</script>

<style scoped>
  .history-page__scroll {
    min-height: 0;
    overflow-y: auto;
  }

  .history-page__swatch {
    border-radius: 50%;
    flex: none;
    height: 12px;
    width: 12px;
  }

  .history-page__swatch--hollow {
    border: 2px solid rgb(var(--v-theme-on-surface));
  }

  /* The notes' own grid (NotesGrid), so the view mode and card size settings apply */
  .history-grid {
    align-items: start;
    display: grid;
    gap: 16px;
    grid-template-columns: repeat(auto-fill, minmax(min(var(--card-width), 100%), 1fr));
  }

  .history-grid--continuous {
    grid-template-columns: minmax(0, 1fr);
  }
</style>

<i18n lang="json" locale="en">
{
  "empty": "No history yet. Changes show up here once they sync.",
  "notes": "1 note | {n} notes",
  "groups": "1 group | {n} groups",
  "now": "Now",
  "unsynced": "Not synced yet",
  "unknownDevice": "Unknown device",
  "kinds": {
    "Web": "Browser",
    "App": "Android app",
    "Device": "Home screen widget",
    "Connector": "Connected app"
  }
}
</i18n>

<i18n lang="json" locale="hu">
{
  "empty": "Még nincsenek előzmények. A változások a szinkronizálás után jelennek meg itt.",
  "notes": "1 jegyzet | {n} jegyzet",
  "groups": "1 csoport | {n} csoport",
  "now": "Most",
  "unsynced": "Még nincs szinkronizálva",
  "unknownDevice": "Ismeretlen eszköz",
  "kinds": {
    "Web": "Böngésző",
    "App": "Android alkalmazás",
    "Device": "Kezdőképernyő-modul",
    "Connector": "Csatlakoztatott alkalmazás"
  }
}
</i18n>
