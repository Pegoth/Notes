<template>
  <PageTitle :title="t('pages./history')" />

  <div class="page">
    <template v-if="points.length > 0">
      <div class="pt-2">
        <HistoryTimeline v-model="selectedKey" :items="timelineItems" />

        <!-- What the selected dot is: the device, the time and how many notes it changed -->
        <div v-if="selected" class="d-flex align-center flex-wrap ga-2 px-4 pb-2 text-body-medium">
          <span class="history-page__swatch" :class="{ 'history-page__swatch--hollow': colorOf(selected) === null }" :style="swatchStyle(selected)" />
          <span class="font-weight-medium">{{ deviceOf(selected) }}</span>
          <span v-if="timeOf(selected)" class="text-medium-emphasis">{{ timeOf(selected) }}</span>
          <span class="text-medium-emphasis">{{ t("notes", changes.length) }}</span>
        </div>
      </div>

      <v-divider />

      <div class="history-page__scroll flex-grow-1">
        <div class="history-grid pa-2" :class="{ 'history-grid--continuous': appStore.notesView === 'continuous' }">
          <HistoryChangeCard
            v-for="change in changes"
            :key="change.noteId"
            :actions="actionsOf(change)"
            :change="change"
            :full="appStore.notesView === 'continuous'"
            :group-name="groupNameOf(change)"
            @restore="openRestore"
          />
        </div>
      </div>
    </template>

    <v-empty-state v-else-if="history !== undefined" icon="mdi-history" :text="t('empty')" />

    <HistoryRestoreDialog v-model="restoreRequest" />
  </div>
</template>

<script setup lang="ts">
  import type { RestoreRequest } from "@/components/HistoryRestoreDialog.vue"
  import type { TimelineItem } from "@/components/HistoryTimeline.vue"
  import { currentDatabase, MetaKeys } from "@/db/database.ts"
  import { useLiveQuery } from "@/db/useLiveQuery.ts"
  import { useAppStore } from "@/stores/app.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import {
    groupPoints,
    type HistoryPoint,
    type NoteChange,
    pointChanges,
    unsyncedChanges,
    unsyncedPoint,
    versionsByNote
  } from "@/utils/historyState.ts"
  import { describeUserAgent } from "@/utils/userAgent.ts"

  // Device colours, in the order devices first appear; readable on both themes and apart from the diff's green and red
  const DEVICE_COLORS = ["#1e88e5", "#8e24aa", "#f4511e", "#00897b", "#d81b60", "#3949ab", "#6d4c41", "#00acc1"]
  const IMPORTED_COLOR = "#9e9e9e"
  const DEFAULT_MERGE_MINUTES = 10

  const { t, d, locale } = useI18n()
  const appStore = useAppStore()
  const notesStore = useNotesStore()
  const db = currentDatabase()

  const history = useLiveQuery(() => db.history.toArray(), undefined)
  const mergeWithinMinutes = useLiveQuery(async() => (await db.meta.get(MetaKeys.historyMergeWithinMinutes))?.value as number | undefined, undefined)

  const byNote = computed(() => versionsByNote(history.value ?? []))
  const unsynced = computed(() => unsyncedChanges(byNote.value, notesStore.notes))
  const points = computed<HistoryPoint[]>(() => {
    const result = groupPoints(history.value ?? [], mergeWithinMinutes.value ?? DEFAULT_MERGE_MINUTES)
    return unsynced.value.length > 0 ? [...result, unsyncedPoint()] : result
  })

  // #region Selection
  // The newest dot stays selected as new ones arrive, until another one is picked
  const followNewest = ref(true)
  const pickedKey = ref<string>()
  const selectedKey = computed({
    get: () => {
      const newest = points.value.at(-1)?.key
      return followNewest.value || !points.value.some(point => point.key === pickedKey.value) ? newest : pickedKey.value
    },
    set: key => {
      pickedKey.value = key
      followNewest.value = key === points.value.at(-1)?.key
    }
  })

  const selected = computed(() => points.value.find(point => point.key === selectedKey.value))
  const changes = computed<NoteChange[]>(() => {
    if (!selected.value) {
      return []
    }

    return selected.value.kind === "unsynced" ? unsynced.value : pointChanges(byNote.value, selected.value)
  })
  // #endregion

  // #region Labels
  function deviceOf(point: HistoryPoint) {
    if (point.kind === "unsynced") {
      return t("unsynced")
    }

    if (point.kind === "imported") {
      return t("imported")
    }

    return point.deviceName ?? describeUserAgent(point.userAgent) ?? (point.sessionKind ? t(`kinds.${point.sessionKind}`) : t("unknownDevice"))
  }

  // Each device keeps its colour across the timeline
  const deviceColors = computed(() => {
    const colors = new Map<string, string>()
    for (const point of points.value) {
      if (point.kind === "change" && !colors.has(deviceOf(point))) {
        colors.set(deviceOf(point), DEVICE_COLORS[colors.size % DEVICE_COLORS.length]!)
      }
    }

    return colors
  })

  function colorOf(point: HistoryPoint): string | null {
    if (point.kind === "unsynced") {
      return null
    }

    return point.kind === "imported" ? IMPORTED_COLOR : deviceColors.value.get(deviceOf(point))!
  }

  function swatchStyle(point: HistoryPoint) {
    const color = colorOf(point)
    return color === null ? undefined : { backgroundColor: color }
  }

  // The imported versions carry each note's last edit before history, so their point has no time of its own
  function timeOf(point: HistoryPoint) {
    if (point.kind !== "change" || !point.start || !point.end) {
      return undefined
    }

    const start = new Date(point.start)
    const end = new Date(point.end)
    const text = d(start, "shortDateTime")
    // A burst shows its end too, when it lasted a minute or more
    if (end.getTime() - start.getTime() < 60_000) {
      return text
    }

    return `${text} – ${start.toDateString() === end.toDateString() ? end.toLocaleTimeString(locale.value, { timeStyle: "short" }) : d(end, "shortDateTime")}`
  }

  function dayOf(point: HistoryPoint) {
    if (point.kind === "change" && point.start) {
      return new Date(point.start).toLocaleDateString(locale.value, { month: "short", day: "numeric" })
    }

    return point.kind === "imported" ? t("before") : t("now")
  }

  const timelineItems = computed<TimelineItem[]>(() => points.value.map(point => ({
    key: point.key,
    color: colorOf(point),
    label: [deviceOf(point), timeOf(point)].filter(Boolean).join(", "),
    day: dayOf(point)
  })))

  const groupNames = computed(() => new Map(notesStore.liveGroups.map(group => [group.id, group.name])))
  const notesById = computed(() => new Map(notesStore.notes.map(note => [note.id, note])))

  // The note's group now, or the one it was in when deleted
  function groupNameOf(change: NoteChange) {
    const note = notesById.value.get(change.noteId)
    const groupId = note && !note.deleted ? note.groupId : change.version?.groupId
    return groupId ? groupNames.value.get(groupId) : undefined
  }
  // #endregion

  // #region Restore
  const restoreRequest = shallowRef<RestoreRequest | null>(null)

  /**
   * The buttons of a card. A live note can have an edit undone or a version restored; a note that isn't live can be brought back, from its
   * delete or from any version. The local edits not synced yet have none.
   */
  function actionsOf(change: NoteChange): ("undo" | "restore")[] {
    if (selected.value?.kind === "unsynced") {
      return []
    }

    const note = notesById.value.get(change.noteId)
    const live = note !== undefined && !note.deleted
    if (change.kind === "Deleted") {
      return live ? [] : ["restore"]
    }

    return live && change.kind === "Edited" && change.before ? ["undo", "restore"] : ["restore"]
  }

  function openRestore(change: NoteChange, mode: "undo" | "restore") {
    restoreRequest.value = { change, mode, latest: byNote.value.get(change.noteId)?.at(-1) }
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

  /* The notes' own grid (NotesGrid), so the view mode setting applies */
  .history-grid {
    align-items: start;
    display: grid;
    gap: 16px;
    grid-template-columns: repeat(auto-fill, minmax(260px, 1fr));
  }

  .history-grid--continuous {
    grid-template-columns: minmax(0, 1fr);
  }
</style>

<i18n lang="json" locale="en">
{
  "empty": "No history yet. Changes show up here once they sync.",
  "notes": "1 note | {n} notes",
  "now": "Now",
  "before": "Before",
  "unsynced": "Not synced yet",
  "imported": "Before history",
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
  "now": "Most",
  "before": "Korábban",
  "unsynced": "Még nincs szinkronizálva",
  "imported": "Az előzmények előtt",
  "unknownDevice": "Ismeretlen eszköz",
  "kinds": {
    "Web": "Böngésző",
    "App": "Android alkalmazás",
    "Device": "Kezdőképernyő-modul",
    "Connector": "Csatlakoztatott alkalmazás"
  }
}
</i18n>
