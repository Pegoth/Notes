/* eslint-disable unicorn/no-this-outside-of-class */
import { defineStore } from "pinia"
import { currentDatabase, type NotesDatabase } from "@/db/database.ts"

// Raised by every load and unload, so a load that finishes after the next one started is dropped
let generation = 0

/**
 * The values the notes' sliders are set to on this device. They are read from the local database once and written through to it; they never sync.
 * Another tab sees a change the next time it opens the database.
 */
export const useSlidersStore = defineStore("sliders", {
  state: () => ({
    // By note id, then by variable name; a slider at its default value has none
    values: {} as Record<string, Record<string, number>>
  }),
  actions: {
    /**
     * Reads the values of the user's database, and drops those of notes that are gone.
     */
    async load(db: NotesDatabase) {
      const current = ++generation
      this.$reset()

      const records = await db.sliders.toArray()
      const noteIds = [...new Set(records.map(record => record.noteId))]
      const notes = await db.notes.bulkGet(noteIds)
      const gone = new Set(noteIds.filter((_, index) => notes[index]?.deleted !== false))
      if (gone.size > 0) {
        await db.sliders.bulkDelete(records.filter(record => gone.has(record.noteId)).map(record => [record.noteId, record.name] as [string, string]))
      }

      if (current !== generation) {
        return
      }

      const values: Record<string, Record<string, number>> = {}
      for (const record of records) {
        if (!gone.has(record.noteId)) {
          (values[record.noteId] ??= {})[record.name] = record.value
        }
      }

      this.values = values
    },
    unload() {
      generation++
      this.$reset()
    },
    /**
     * Sets a slider's value, or clears it (back to the default) with undefined.
     */
    set(noteId: string, name: string, value: number | undefined) {
      const db = currentDatabase()
      if (value === undefined) {
        if (this.values[noteId]) {
          delete this.values[noteId][name]
        }

        db.sliders.delete([noteId, name]).catch((error: unknown) => console.error(error))
      } else {
        (this.values[noteId] ??= {})[name] = value
        db.sliders.put({ noteId, name, value }).catch((error: unknown) => console.error(error))
      }
    }
  }
})
