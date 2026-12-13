<template>
  <v-dialog max-width="100%" scrollable width="640px">
    <template #activator="{ props: activatorProps }">
      <slot name="activator" :props="activatorProps" />
    </template>

    <template #default="{ isActive }">
      <v-card>
        <v-toolbar :title="t('title')">
          <template #append>
            <v-btn :aria-label="t('close')" icon="mdi-close" @click="isActive.value = false" />
          </template>
        </v-toolbar>

        <!-- The tags are code, never messages: vue-i18n would read their braces as placeholders -->
        <v-card-text class="format-help">
          <p class="mb-4">{{ t("intro") }}</p>

          <!-- Two columns, with the example under the name, so the table fits a phone -->
          <v-table density="compact">
            <thead>
              <tr>
                <th>{{ t("format") }}</th>
                <th>{{ t("tags") }}</th>
              </tr>
            </thead>

            <tbody>
              <tr v-for="row in rows" :key="row.command">
                <td class="py-1">
                  <div>{{ t(`commands.${row.command}`) }}</div>
                  <div class="text-medium-emphasis"><FormattedText :text="row.example" /></div>
                </td>

                <td class="py-1">
                  <code v-for="tags in row.tags" :key="tags" class="format-help__code">{{ tags }}</code>
                </td>
              </tr>
            </tbody>
          </v-table>

          <h3 class="text-subtitle-1 mt-4">{{ t("colors") }}</h3>

          <div class="d-flex flex-wrap ga-3">
            <code v-for="name in colorNames" :key="name" class="format-help__code"><FormattedText :text="`\${c:${name}}${name}\${/c}`" /></code>
          </div>

          <h3 class="text-subtitle-1 mt-4">{{ t("sizes") }}</h3>

          <div class="d-flex flex-wrap align-baseline ga-4">
            <FormattedText v-for="(_, level) in FORMAT_SIZES" :key="level" :text="`\${s:${level}}${level}\${/s}`" />
          </div>

          <h3 class="text-subtitle-1 mt-4">{{ t("separator") }}</h3>

          <p class="mb-2">{{ t("separatorText") }}</p>

          <div class="d-flex align-center ga-4">
            <code class="format-help__code format-help__lines">{{ separatorExample }}</code>
            →
            <div class="format-help__lines flex-grow-1"><FormattedText :text="separatorExample" /></div>
          </div>

          <h3 class="text-subtitle-1 mt-4">{{ t("code") }}</h3>

          <p class="mb-2">{{ t("codeText") }}</p>

          <!-- Above each other: a code line is too long to share the width on a phone -->
          <code class="format-help__code format-help__lines d-block mb-2">{{ codeExample }}</code>
          <div class="format-help__lines"><FormattedText :text="codeExample" /></div>

          <h3 class="text-subtitle-1 mt-4">{{ t("rules") }}</h3>

          <ul class="format-help__rules">
            <li>
              {{ t("combine") }}
              <code class="format-help__code">{{ combined }}</code>
              → <FormattedText :text="combined" />
            </li>

            <li>{{ t("lines") }}</li>
            <li>{{ t("case") }}</li>
            <li>{{ t("unpaired") }}</li>
            <li>{{ t("buttons") }}</li>
            <li>{{ t("codeButton") }}</li>
            <li>{{ t("titles") }}</li>
          </ul>
        </v-card-text>
      </v-card>
    </template>
  </v-dialog>
</template>

<script setup lang="ts">
  import { FORMAT_COLORS, FORMAT_NAMES, FORMAT_SIZES, type FormatColor, type FormatCommand } from "@/utils/textFormat.ts"

  const { t } = useI18n()

  // Each command with both spellings of its tags, and an example of it
  const examples: Record<FormatCommand, { value?: string, example: string }> = {
    bold: { example: "${b}bold${/b}" },
    italic: { example: "${i}italic${/i}" },
    underline: { example: "${u}underline${/u}" },
    color: { value: "red", example: "${c:red}red${/c}" },
    size: { value: "2", example: "${s:2}size 2${/s}" },
    power: { example: "a${pow}2${/pow}" },
    subscript: { example: "H${sub}2${/sub}O" },
    code: { example: "${code}x = 1${/code}" }
  }

  const rows = (Object.keys(examples) as FormatCommand[]).map(command => {
    const { value, example } = examples[command]
    const [short, long] = FORMAT_NAMES[command]
    return {
      command,
      // Code has one spelling
      tags: [...new Set([
        `\${${short}${value === undefined ? "" : `:${value}`}}…\${/${short}}`,
        `\${${long}${value === undefined ? "" : `=${value}`}}…\${/${long}}`
      ])],
      example
    }
  })

  const colorNames = Object.keys(FORMAT_COLORS) as FormatColor[]
  const combined = "${c:red}${b}this${/b} is red${/c}"
  const separatorExample = computed(() => `${t("above")}\n---\n${t("below")}`)
  const codeExample = "${code}\nfor (let i = 0; i < 3; i++) {\n  print(\"---\" + i)\n}\n${/code}"
</script>

<style scoped>
  .format-help__code {
    font-family: ui-monospace, "Cascadia Mono", Consolas, monospace;
    font-size: 0.875em;
    white-space: nowrap;
  }

  td .format-help__code {
    display: block;
  }

  .format-help__lines {
    white-space: pre-wrap;
  }

  .format-help__rules {
    padding-inline-start: 20px;
  }
</style>

<i18n lang="json" locale="en">
{
  "title": "Formatting",
  "close": "Close",
  "intro": "Put text between an opening and a closing tag to format it. The note's cards, its preview and the Android widgets show it formatted; the editor shows the tags.",
  "format": "Format",
  "tags": "Tags",
  "commands": {
    "bold": "Bold",
    "italic": "Italic",
    "underline": "Underline",
    "color": "Color",
    "size": "Size (0–4, 1 is normal)",
    "power": "Superscript",
    "subscript": "Subscript",
    "code": "Code"
  },
  "colors": "Colors",
  "sizes": "Sizes",
  "separator": "Separator",
  "separatorText": "A line of three or more hyphens and nothing else, or a checklist entry like that, is shown as a line across the note.",
  "above": "Above",
  "below": "Below",
  "code": "Code",
  "codeText": "Code is shown as typed, in a font whose characters are all equally wide: tags and hyphens inside it stay text. When its two tags are alone on their lines, it is a box of its own with a Copy button.",
  "rules": "Rules",
  "combine": "Formats can be combined and put inside each other:",
  "lines": "A format can run over several lines.",
  "case": "Capital letters don't matter in the tags.",
  "unpaired": "A tag without its pair, or with a mistake in it, is shown as typed.",
  "buttons": "The buttons above the note put the tags around the selected text; pressing one again on the same text removes them.",
  "codeButton": "The Code button makes a box of whole selected lines and inline code of anything else; inside code it takes the code away, and the other buttons do nothing there.",
  "titles": "Titles aren't formatted."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Formázás",
  "close": "Bezárás",
  "intro": "A szöveg formázásához tegye egy nyitó és egy záró címke közé. A jegyzet kártyái, előnézete és az Android-widgetek formázva mutatják; a szerkesztő a címkéket mutatja.",
  "format": "Formátum",
  "tags": "Címkék",
  "commands": {
    "bold": "Félkövér",
    "italic": "Dőlt",
    "underline": "Aláhúzott",
    "color": "Szín",
    "size": "Méret (0–4, az 1 a normál)",
    "power": "Felső index",
    "subscript": "Alsó index",
    "code": "Kód"
  },
  "colors": "Színek",
  "sizes": "Méretek",
  "separator": "Elválasztó",
  "separatorText": "A csak három vagy több kötőjelből álló sor, vagy egy ilyen listaelem, vonalként jelenik meg a jegyzetben.",
  "above": "Fent",
  "below": "Lent",
  "code": "Kód",
  "codeText": "A kód úgy jelenik meg, ahogy begépelte, egyforma szélességű betűkkel: a benne lévő címkék és kötőjelek szövegek maradnak. Ha a két címkéje külön sorban áll, saját keretet kap Másolás gombbal.",
  "rules": "Szabályok",
  "combine": "A formátumok kombinálhatók és egymásba ágyazhatók:",
  "lines": "Egy formátum több soron át is tarthat.",
  "case": "A címkékben a kis- és nagybetű nem számít.",
  "unpaired": "A pár nélküli vagy hibás címke úgy jelenik meg, ahogy begépelte.",
  "buttons": "A jegyzet feletti gombok a kijelölt szöveg köré teszik a címkéket; ugyanazon a szövegen újra megnyomva eltávolítják őket.",
  "codeButton": "A Kód gomb a teljes kijelölt sorokból keretes kódot, minden másból soron belüli kódot készít; kódon belül megszünteti a kódot, a többi gomb pedig ott nem csinál semmit.",
  "titles": "A címek nem formázhatók."
}
</i18n>
