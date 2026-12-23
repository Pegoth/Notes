import { afterEach, beforeEach, describe, expect, it, vi } from "vitest"

vi.mock("virtual:pwa-register", () => ({ registerSW: () => async() => {} }))

const reload = vi.fn()
const update = vi.fn(async() => {})
const registration = { installing: null as object | null, waiting: null, update }
const serviceWorker = { controller: null as object | null, getRegistration: async() => registration }

// The module remembers the worker it was loaded from, so every test loads it anew
async function load(controller: object | null) {
  serviceWorker.controller = controller
  return await import("@/services/pwa.ts")
}

describe("updateOutdatedClient", () => {
  beforeEach(() => {
    vi.resetModules()
    vi.clearAllMocks()
    registration.installing = null
    vi.stubGlobal("navigator", { serviceWorker, onLine: true })
    vi.stubGlobal("location", { reload })
  })

  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it("reloads when another tab has already taken the new version", async() => {
    const { updateOutdatedClient } = await load({})
    serviceWorker.controller = {}

    expect(await updateOutdatedClient()).toBe(true)
    expect(reload).toHaveBeenCalledOnce()
    expect(update).not.toHaveBeenCalled()
  })

  it("doesn't reload when the server has nothing newer", async() => {
    const { updateOutdatedClient } = await load({})

    expect(await updateOutdatedClient()).toBe(false)
    expect(update).toHaveBeenCalledOnce()
    expect(reload).not.toHaveBeenCalled()
  })

  it("waits for a new version that is being installed", async() => {
    const { updateOutdatedClient } = await load({})
    registration.installing = {}

    expect(await updateOutdatedClient()).toBe(true)
    expect(reload).not.toHaveBeenCalled()
  })

  it("leaves a page without a worker to the caller", async() => {
    const { updateOutdatedClient } = await load(null)

    expect(await updateOutdatedClient()).toBe(false)
    expect(reload).not.toHaveBeenCalled()
  })
})
