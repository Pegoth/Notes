import { describe, expect, it } from "vitest"
import { confirmations, noticeViews } from "@/utils/notices.ts"

type Messages = { [key: string]: string | Messages }

// The source of every component
const sources = import.meta.glob<string>("../**/*.vue", { query: "?raw", import: "default", eager: true })

function messagesOf(file: string): Record<string, Messages> {
  const blocks = sources[file]!.matchAll(/<i18n lang="json" locale="(\w+)">(.*?)<\/i18n>/gs)
  return Object.fromEntries([...blocks].map(([, locale, json]) => [locale!, JSON.parse(json!) as Messages]))
}

// Every text by its path, with the names of its placeholders. Hungarian can use {n} where English has "1 …"
function placeholders(messages: Messages, path = ""): Record<string, string[]> {
  return Object.fromEntries(Object.entries(messages).flatMap(([key, value]) => typeof value === "string"
    ? [[path + key, [...new Set(value.match(/\{\w+\}/g))].toSorted()]]
    : Object.entries(placeholders(value, `${path}${key}.`))))
}

describe("the texts of the components", () => {
  it.each(Object.keys(sources).filter(file => sources[file]!.includes("<i18n")))("%s has the same in both languages", file => {
    const { en, hu } = messagesOf(file)
    expect(placeholders(hu!)).toEqual(placeholders(en!))
  })

  it("has a title, a text and its buttons for every notification", () => {
    const texts = Object.keys(placeholders(messagesOf("../components/NotificationBell.vue").en!))
    const views = Object.entries(noticeViews)
    expect(texts).toEqual(expect.arrayContaining(views.flatMap(([kind, { actions }]) => [`${kind}.title`, `${kind}.text`, ...actions.map(action => `actions.${action}`)])))
    expect(texts).toEqual(expect.arrayContaining(Object.keys(confirmations).flatMap(action => [`confirm.${action}.title`, `confirm.${action}.text`])))
    expect(texts).toEqual(expect.arrayContaining(["Stopped", "Deleted", "AccountDeleted"].map(reason => `ShareEnded.${reason}`)))
  })
})
