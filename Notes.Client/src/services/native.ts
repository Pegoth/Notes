import type { WidgetResponse } from "@/models/api.ts"
import type { NotesViewMode } from "@/stores/app.ts"
import { closeNoteDialog, openNoteDialog } from "@/composables/useNoteDialog.ts"
import { currentDatabase, MetaKeys } from "@/db/database.ts"
import router from "@/router"
import { useApi } from "@/services/api.ts"
import { ApiError } from "@/services/apiError.ts"
import { useAppStore } from "@/stores/app.ts"
import { useNotesStore } from "@/stores/notes.ts"
import { useSessionStore } from "@/stores/session.ts"
import { useSyncStore } from "@/stores/sync.ts"

// The Android app's JS bridge. The app injects window.NotesNative into the pages of its server; in a browser it is missing.

interface NativeObject extends EventTarget {
  postMessage: (message: string) => void
}

declare global {
  interface Window {
    NotesNative?: NativeObject
  }
}

/**
 * What the app reports in its hello.
 */
export interface NativeInfo {
  appVersion: string
  // Names this app's sessions in the Sessions list
  deviceName: string
  // False also after the server refused the widgets' token
  hasDeviceToken: boolean
  // 0 is off
  widgetRefreshMinutes: number
  // The app takes openLink (since 1.6.0)
  opensLinks?: boolean
  // The app takes eraseDevice (since 1.6.0)
  erasesDevice?: boolean
  // Pages of the app can use passkeys (since 1.7.0, with a WebView that knows them)
  supportsPasskeys?: boolean
  // The widgets show whole notes in the continuous view (since 1.9.0)
  widgetsFollowView?: boolean
}

// Native → JS
type IncomingMessage = ({ type: "hello" } & NativeInfo) |
  { type: "syncNow" | "deviceTokenInvalid" | "back" } |
  { type: "openNote" | "openGroup", id: string } |
  { type: "openShare", token: string }

// JS → native
type OutgoingMessage = { type: "hello" | "loggedIn" | "clearDeviceToken" | "eraseDevice" | "openNativeSettings" } |
  // The local data for the widgets; pending: the server doesn't have every local change yet
  { type: "snapshot", pending: boolean, data: WidgetResponse } |
  { type: "setDeviceToken", sessionId: number, token: string } |
  { type: "theme", dark: boolean } |
  { type: "locale", locale: string } |
  // The widgets' cards show the start of a note, or whole notes in the continuous view
  { type: "notesView", view: NotesViewMode } |
  { type: "setWidgetRefresh", minutes: number } |
  { type: "openLink", address: string } |
  // While the note dialog is open, Back closes it
  { type: "noteDialog", open: boolean }

/**
 * The widget refresh intervals in minutes, 0 being off (AppSettings.WidgetRefreshChoices).
 */
export const WIDGET_REFRESH_CHOICES = [0, 15, 30, 60, 120, 360]

// How long the login page waits for the hello (it carries the device name)
const HELLO_TIMEOUT = 1000
// The snapshot follows the local data this long after its last change
const SNAPSHOT_DELAY = 1000

const bridge = typeof window === "undefined" ? undefined : window.NotesNative

/**
 * Whether the page runs inside the Android app.
 */
export const isNativeApp = bridge !== undefined

/**
 * The app's hello, once it answered.
 */
export const nativeInfo = shallowRef<NativeInfo>()

let resolveHello: ((info: NativeInfo) => void) | undefined
const helloReceived = new Promise<NativeInfo>(resolve => {
  resolveHello = resolve
})

function post(message: OutgoingMessage) {
  bridge?.postMessage(JSON.stringify(message))
}

function onMessage(event: Event) {
  const { data } = event as MessageEvent<unknown>
  if (typeof data !== "string") {
    return
  }

  let message: IncomingMessage
  try {
    message = JSON.parse(data) as IncomingMessage
  } catch {
    return
  }

  switch (message.type) {
    case "hello": {
      const { type: _type, ...info } = message
      nativeInfo.value = info
      resolveHello?.(info)
      void ensureDeviceToken()
      break
    }
    // The app came to the foreground
    case "syncNow": {
      void useSyncStore().syncNow()
      void ensureDeviceToken()
      break
    }
    // A widget was tapped
    case "openNote": {
      void openNote(message.id)
      break
    }
    case "openGroup": {
      void router.push(`/groups/${message.id}`)
      break
    }
    // The browser handed a sharing link over
    case "openShare": {
      void router.push({ path: "/share", hash: `#${message.token}` })
      break
    }
    // The server refused the widgets' token (revoked or expired)
    case "deviceTokenInvalid": {
      setHasDeviceToken(false)
      void ensureDeviceToken()
      break
    }
    // Back while the note dialog is open
    case "back": {
      closeNoteDialog(router)
      break
    }
  }
}

/**
 * Connects to the app: keeps it informed of the theme, the language, the notes view and the local data. Does nothing in a browser.
 */
export function startNative() {
  if (!bridge) {
    return
  }

  bridge.addEventListener("message", onMessage)
  post({ type: "hello" })

  const appStore = useAppStore()
  watch(() => appStore.isDarkMode, dark => post({ type: "theme", dark }), { immediate: true })
  watch(() => appStore.locale, locale => post({ type: "locale", locale }), { immediate: true })
  watch(() => appStore.notesView, view => post({ type: "notesView", view }), { immediate: true })

  // Back can't rely on the WebView's history here: Chromium skips entries a script pushed without a tap (a widget opening a note)
  watch(() => router.currentRoute.value.query.note !== undefined, open => post({ type: "noteDialog", open }), { immediate: true })

  // The store replaces its arrays on every database change; a finished sync also moves the cursor and clears pending
  const notesStore = useNotesStore()
  const syncStore = useSyncStore()
  watch([() => notesStore.notes, () => notesStore.groups, () => syncStore.status], scheduleSnapshot)

  // A token request that found no network is tried again
  window.addEventListener("online", () => void ensureDeviceToken())
}

/**
 * The app's hello: undefined in a browser, or when the app doesn't answer in time.
 */
export function getNativeInfo(): Promise<NativeInfo | undefined> {
  if (!bridge) {
    return Promise.resolve(undefined)
  }

  return Promise.race([helloReceived, new Promise<undefined>(resolve => setTimeout(resolve, HELLO_TIMEOUT))])
}

/**
 * A login set the session cookie: the app writes it to disk at once, and the widgets get a token of the new session.
 */
export function notifyLoggedIn() {
  post({ type: "loggedIn" })
  lastSnapshot = undefined
  void ensureDeviceToken(true)
}

/**
 * Logout: the app forgets the widgets' device token and data.
 */
export function clearNativeDeviceToken() {
  clearTimeout(snapshotTimer)
  snapshotTimer = undefined
  lastSnapshot = undefined
  post({ type: "clearDeviceToken" })
  setHasDeviceToken(false)
}

/**
 * The notes of this page were deleted because the user erased the device: the app forgets everything too, the server address included. One that can't yet
 * forgets the widgets' data.
 */
export async function eraseNativeApp() {
  const info = await getNativeInfo()
  if (info?.erasesDevice) {
    post({ type: "eraseDevice" })
  } else {
    clearNativeDeviceToken()
  }
}

export function setWidgetRefresh(minutes: number) {
  post({ type: "setWidgetRefresh", minutes })
  if (nativeInfo.value) {
    nativeInfo.value = { ...nativeInfo.value, widgetRefreshMinutes: minutes }
  }
}

/**
 * Opens a link of a note in the phone's browser, those to this server too.
 * @returns False in a browser, and in an app that can't: the page then opens it itself.
 */
export function openNativeLink(address: string): boolean {
  if (!nativeInfo.value?.opensLinks) {
    return false
  }

  post({ type: "openLink", address })
  return true
}

/**
 * Opens the app's own settings (the server address).
 */
export function openNativeSettings() {
  post({ type: "openNativeSettings" })
}

// #region Widgets
let snapshotTimer: ReturnType<typeof setTimeout> | undefined
// The last snapshot sent, so an unchanged one isn't sent again
let lastSnapshot: string | undefined
let mintingToken = false
// The server said this session can't have a device session (a web session inside the app); not asked again until the page reloads
let tokenRefused = false

function setHasDeviceToken(hasDeviceToken: boolean) {
  if (nativeInfo.value) {
    nativeInfo.value = { ...nativeInfo.value, hasDeviceToken }
  }
}

/**
 * Gives the widgets a device session when they have none. After a login it always makes a new one, because the stored token may
 * belong to an earlier session.
 */
async function ensureDeviceToken(afterLogin = false) {
  if (!bridge || mintingToken || tokenRefused || !useSessionStore().isLoggedIn || !navigator.onLine) {
    return
  }

  const info = nativeInfo.value ?? await getNativeInfo()
  if (!info || (info.hasDeviceToken && !afterLogin)) {
    return
  }

  mintingToken = true
  try {
    const { sessionId, token } = await useApi().accountApi.createDeviceSession({ deviceName: info.deviceName })
    post({ type: "setDeviceToken", sessionId, token })
    setHasDeviceToken(true)
  } catch(error) {
    // The API layer reported it; a network error is tried again later
    if (error instanceof ApiError && error.status === 403) {
      tokenRefused = true
    }
  } finally {
    mintingToken = false
  }
}

function scheduleSnapshot() {
  clearTimeout(snapshotTimer)
  snapshotTimer = setTimeout(() => {
    snapshotTimer = undefined
    void publishSnapshot()
  }, SNAPSHOT_DELAY)
}

/**
 * Sends the signed-in user's local data to the app, which shows it in the widgets at once.
 */
async function publishSnapshot() {
  const notesStore = useNotesStore()
  const syncStore = useSyncStore()
  const userId = syncStore.userId
  if (userId === undefined || !notesStore.loaded) {
    return
  }

  let revision: number
  try {
    const cursor = await currentDatabase().meta.get(MetaKeys.cursor)
    revision = typeof cursor?.value === "number" ? cursor.value : 0
  } catch {
    // Logged out meanwhile
    return
  }

  if (syncStore.userId !== userId) {
    return
  }

  const message = JSON.stringify({
    type: "snapshot",
    pending: notesStore.unsyncedCount > 0,
    data: {
      revision,
      groups: notesStore.liveGroups.map(group => ({ id: group.id, name: group.name, hiddenFromHome: group.hiddenFromHome })),
      notes: notesStore.liveNotes.map(note => ({
        id: note.id,
        groupId: note.groupId,
        type: note.type,
        title: note.title,
        pinned: note.pinned,
        text: note.type === "Text" ? note.text : null,
        items: note.type === "Checklist" ? note.items : null
      }))
    }
  } satisfies OutgoingMessage)

  if (message !== lastSnapshot) {
    lastSnapshot = message
    bridge?.postMessage(message)
  }
}

// Opens the note over the notes page that is open, or over all notes
function openNote(id: string) {
  const { path } = router.currentRoute.value
  const isNotesPage = path === "/" || path.startsWith("/groups/")
  return openNoteDialog(router, isNotesPage ? path : "/", id)
}
// #endregion
