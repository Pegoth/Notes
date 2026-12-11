import type { NoteType } from "@/models/api.ts"
import { computed } from "vue"
import { type LocationQuery, type Router, useRoute, useRouter } from "vue-router"

// The note query value that opens a new note
export const NEW_NOTE = "new"

// Marks the history entry the app pushed to open the dialog, so closing it can go back instead
const stateKey = "noteDialog"

/**
 * Opens a note on a notes page from outside the page (a widget tap), with a history entry that closing the dialog goes back from. When a
 * dialog is already open on that page (left open when the app went to the background), it shows the note instead, so Back still closes it.
 */
export function openNoteDialog(router: Router, path: string, id: string) {
  const current = router.currentRoute.value
  if (current.path === path && current.query.note !== undefined) {
    return router.replace({ path, query: { note: id }, state: { [stateKey]: history.state?.[stateKey] === true } })
  }

  return router.push({ path, query: { note: id }, state: { [stateKey]: true } })
}

function withoutNote(query: LocationQuery): LocationQuery {
  const { note: _note, type: _type, ...rest } = query
  return rest
}

/**
 * Closes the dialog: goes back from the entry that opened it, or removes the query when there is none. Also outside components (the Android
 * app's Back).
 */
export function closeNoteDialog(router: Router) {
  if (history.state?.[stateKey]) {
    router.back()
    return
  }

  void router.replace({ query: withoutNote(router.currentRoute.value.query) })
}

/**
 * Opens and closes the note editor, which follows the `note` query (plan §3.5). Opening pushes a history entry, so Back closes the dialog.
 */
export function useNoteDialog() {
  const route = useRoute()
  const router = useRouter()

  // The note in the query: an id, NEW_NOTE, or undefined when the dialog is closed
  const noteQuery = computed(() => typeof route.query.note === "string" ? route.query.note : undefined)
  // The type of a new note
  const newType = computed<NoteType>(() => route.query.type === "checklist" ? "Checklist" : "Text")

  function open(id: string) {
    return router.push({ query: { ...withoutNote(route.query), note: id }, state: { [stateKey]: true } })
  }

  function openNew(type: NoteType) {
    return router.push({
      query: { ...withoutNote(route.query), note: NEW_NOTE, type: type === "Checklist" ? "checklist" : undefined },
      state: { [stateKey]: true }
    })
  }

  /**
   * Shows another note in the open dialog (a new note got its id), without a new history entry.
   */
  function replace(id: string) {
    return router.replace({ query: { ...withoutNote(route.query), note: id } })
  }

  function close() {
    closeNoteDialog(router)
  }

  /**
   * A page opened with the note query (a link, or a new tab) has no entry to go back to. Adds one, so Back closes the dialog first.
   */
  async function addBackEntry() {
    const note = noteQuery.value
    if (note === undefined || history.state?.[stateKey]) {
      return
    }

    const { query } = route
    await router.replace({ query: withoutNote(query) })
    await router.push({ query, state: { [stateKey]: true } })
  }

  return { noteQuery, newType, open, openNew, replace, close, addBackEntry }
}
