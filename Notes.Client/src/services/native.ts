import { useAppStore } from "@/stores/app.ts"
import { useSyncStore } from "@/stores/sync.ts"

// The Android app's JS bridge (plan §4.3). The app injects window.NotesNative into the pages of its server; in a browser it is missing.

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
  hasDeviceToken: boolean
  // 0 is off
  widgetRefreshMinutes: number
}

// Native → JS
type IncomingMessage = ({ type: "hello" } & NativeInfo) | { type: "syncNow" }

// JS → native
type OutgoingMessage = { type: "hello" | "loggedIn" | "clearDeviceToken" | "openNativeSettings" } |
  { type: "theme", dark: boolean } |
  { type: "locale", locale: string } |
  { type: "setWidgetRefresh", minutes: number }

/**
 * The widget refresh intervals in minutes, 0 being off (AppSettings.WidgetRefreshChoices).
 */
export const WIDGET_REFRESH_CHOICES = [0, 15, 30, 60, 120, 360]

// How long the login page waits for the hello (it carries the device name)
const HELLO_TIMEOUT = 1000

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
      break
    }
    // The app came to the foreground
    case "syncNow": {
      void useSyncStore().syncNow()
      break
    }
  }
}

/**
 * Connects to the app, and keeps it informed of the theme and the language. Does nothing in a browser.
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
 * A login set the session cookie: the app writes it to disk at once.
 */
export function notifyLoggedIn() {
  post({ type: "loggedIn" })
}

/**
 * Logout: the app forgets the widgets' device token.
 */
export function clearNativeDeviceToken() {
  post({ type: "clearDeviceToken" })
  if (nativeInfo.value) {
    nativeInfo.value = { ...nativeInfo.value, hasDeviceToken: false }
  }
}

export function setWidgetRefresh(minutes: number) {
  post({ type: "setWidgetRefresh", minutes })
  if (nativeInfo.value) {
    nativeInfo.value = { ...nativeInfo.value, widgetRefreshMinutes: minutes }
  }
}

/**
 * Opens the app's own settings (the server address).
 */
export function openNativeSettings() {
  post({ type: "openNativeSettings" })
}
