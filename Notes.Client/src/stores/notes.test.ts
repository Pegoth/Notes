import type { ChecklistItemData } from "@/models/api.ts"
import Dexie from "dexie"
import { createPinia, setActivePinia } from "pinia"
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest"
import { useTicking } from "@/composables/useTicking.ts"
import { closeDatabase, type NotesDatabase, openDatabase } from "@/db/database.ts"
import { useAppStore } from "./app.ts"
import { useNotesStore } from "./notes.ts"

vi.mock("@/services/api.ts", () => ({ useApi: () => ({}) }))

const userId = 9
const sleep = (ms: number) => new Promise(resolve => setTimeout(resolve, ms))
let db: NotesDatabase
let store: ReturnType<typeof useNotesStore>
let noteId: string

function item(id: string, checked = false): ChecklistItemData {
  return { id, text: id, checked, collapsed: false, children: [] }
}

const stored = async() => (await db.notes.get(noteId))!
const shown = async() => (await stored()).items!.map(entry => (entry.checked ? "x" : "") + entry.id).join(" ")

beforeEach(async() => {
  setActivePinia(createPinia())
  vi.stubGlobal("document", { addEventListener() {}, removeEventListener() {}, visibilityState: "visible" })
  db = openDatabase(userId)
  store = useNotesStore()
  store.bind(db)
  noteId = await store.addNote({ type: "Checklist", title: "List", items: [item("A"), item("B"), item("---"), item("C")] })
})

afterEach(async() => {
  store.unbind()
  closeDatabase()
  vi.unstubAllGlobals()
  await Dexie.delete(`notes-${userId}`)
})

describe("moveTickedLater", () => {
  async function tick(id: string) {
    await store.updateNote(noteId, note => ({ items: useTicking().toggle(note.items!, id) }))
    store.moveTickedLater(noteId, id, 20)
  }

  it.each([
    ["bottom", "B --- C xA"],
    ["separator", "B xA --- C"],
    ["off", "xA B --- C"]
  ] as const)("moves a ticked entry in the stored note: %s", async(mode, expected) => {
    useAppStore().moveTicked = mode
    await tick("A")
    expect(await shown()).toBe("xA B --- C")
    await sleep(60)
    expect(await shown()).toBe(expected)
  })

  it("writes nothing when the entry is in its place already", async() => {
    useAppStore().moveTicked = "bottom"
    await tick("C")
    const { localVersion } = await stored()
    await sleep(60)
    expect((await stored()).localVersion).toBe(localVersion)
  })
})

describe("useTicking", () => {
  it.each([
    [0, "separator", "B xA --- C"],
    [0, "off", "xA B --- C"],
    [2, "separator", "xA B --- C"]
  ] as const)("with a wait of %s s and %s, a tick gives %s", async(delay, mode, expected) => {
    Object.assign(useAppStore(), { moveTicked: mode, moveTickedDelay: delay })
    await store.updateNote(noteId, note => ({ items: useTicking().toggle(note.items!, "A") }))
    expect(await shown()).toBe(expected)
  })
})
