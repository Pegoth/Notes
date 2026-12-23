// #region Limits
// The server repeats itself every 25 seconds, so a connection that is silent for longer is dead
const MAX_SILENCE = 60_000
const MIN_BACKOFF = 2000
const MAX_BACKOFF = 300_000
// A connection that lasted this long worked, so the next failure starts from the shortest wait again
const STABLE_AFTER = 60_000
// #endregion

export interface LiveUpdatesConnection {
  // The user's sync revision on the server: at once, after every change, and repeated now and then
  onRevision: (revision: number) => void
  // The connection failed or was ended
  onEnd: () => void
}

export interface LiveUpdatesOptions {
  // Opens the connection and returns what closes it
  open: (connection: LiveUpdatesConnection) => () => void
  // Whether the page should be connected right now: visible and online
  isWanted: () => boolean
  onRevision: (revision: number) => void
  // The connection was lost, and nobody knows why: the session may be over, or the server away
  onLost: () => void
}

/**
 * Keeps an open page connected to the server, to hear of changes at once. The connection only says that there is something to sync, so without one the page
 * still gets everything with its regular syncs.
 */
export class LiveUpdates {
  private readonly options: LiveUpdatesOptions
  private started = false
  private failures = 0
  private openedAt = 0
  private close: (() => void) | undefined
  private silenceTimer: ReturnType<typeof setTimeout> | undefined
  private retryTimer: ReturnType<typeof setTimeout> | undefined

  constructor(options: LiveUpdatesOptions) {
    this.options = options
  }

  start() {
    this.started = true
    globalThis.addEventListener("online", this.update)
    globalThis.addEventListener("offline", this.update)
    document.addEventListener("visibilitychange", this.update)
    this.update()
  }

  stop() {
    if (!this.started) {
      return
    }

    this.started = false
    globalThis.removeEventListener("online", this.update)
    globalThis.removeEventListener("offline", this.update)
    document.removeEventListener("visibilitychange", this.update)
    this.disconnect()
  }

  /**
   * Connects now instead of waiting longer: the server is there again.
   */
  retry() {
    if (this.retryTimer) {
      this.connect()
    }
  }

  /**
   * The page came into view or went out of it, or the network came or went.
   */
  private readonly update = () => {
    if (!this.options.isWanted()) {
      this.disconnect()
    } else if (!this.close) {
      this.failures = 0
      this.connect()
    }
  }

  private connect() {
    this.disconnect()

    // Set by its own closing, so nothing that still arrives from an earlier connection counts
    let isOver = false
    const closeSource = this.options.open({
      onRevision: revision => {
        if (!isOver) {
          this.watch()
          this.options.onRevision(revision)
        }
      },
      onEnd: () => {
        if (!isOver) {
          this.lose()
        }
      }
    })

    this.close = () => {
      isOver = true
      closeSource()
    }

    this.openedAt = Date.now()
    this.watch()
  }

  private disconnect() {
    clearTimeout(this.silenceTimer)
    clearTimeout(this.retryTimer)
    this.silenceTimer = this.retryTimer = undefined
    this.close?.()
    this.close = undefined
  }

  private watch() {
    clearTimeout(this.silenceTimer)
    this.silenceTimer = setTimeout(() => this.lose(), MAX_SILENCE)
  }

  private lose() {
    this.disconnect()
    this.failures = Date.now() - this.openedAt >= STABLE_AFTER ? 1 : this.failures + 1
    this.retryTimer = setTimeout(() => this.connect(), Math.min(MIN_BACKOFF * 2 ** (this.failures - 1), MAX_BACKOFF))
    this.options.onLost()
  }
}
