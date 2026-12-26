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
          <!-- Phones have no drag handles, and a hold can't be seen from the button -->
          <v-alert
            v-if="movable"
            border="start"
            border-color="primary"
            class="mb-4"
            density="compact"
            icon="mdi-cursor-move"
            :text="t('moveText')"
            :title="t('move')"
            variant="tonal"
          />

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

          <h3 class="text-title-medium mt-4">{{ t("colors") }}</h3>

          <div class="d-flex flex-wrap ga-3">
            <code v-for="name in colorNames" :key="name" class="format-help__code"><FormattedText :text="`\${c:${name}}${name}\${/c}`" /></code>
          </div>

          <h3 class="text-title-medium mt-4">{{ t("sizes") }}</h3>

          <div class="d-flex flex-wrap align-baseline ga-4">
            <FormattedText v-for="(_, level) in FORMAT_SIZES" :key="level" :text="`\${s:${level}}${level}\${/s}`" />
          </div>

          <h3 class="text-title-medium mt-4">{{ t("separator") }}</h3>

          <p class="mb-2">{{ t("separatorText") }}</p>

          <div class="d-flex align-center ga-4">
            <code class="format-help__code format-help__lines">{{ separatorExample }}</code>
            →
            <div class="format-help__lines flex-grow-1"><FormattedText :text="separatorExample" /></div>
          </div>

          <h3 class="text-title-medium mt-4">{{ t("code") }}</h3>

          <p class="mb-2">{{ t("codeText") }}</p>

          <!-- Above each other: a code line is too long to share the width on a phone -->
          <code class="format-help__code format-help__lines d-block mb-2">{{ codeExample }}</code>
          <div class="format-help__lines"><FormattedText :text="codeExample" /></div>

          <h3 class="text-title-medium mt-4">{{ t("link") }}</h3>

          <p class="mb-2">{{ t("linkText") }}</p>
          <p>{{ t("linkSite") }}</p>

          <h3 class="text-title-medium mt-4">{{ t("slider") }}</h3>

          <p class="mb-2">{{ t("sliderText") }}</p>

          <code class="format-help__code format-help__lines d-block mb-2">{{ sliderTags }}</code>

          <p class="mb-2">{{ t("calcText") }}</p>

          <code class="format-help__code format-help__lines d-block mb-2">{{ calcTags }}</code>

          <p class="mb-2">{{ t("sliderExample") }}</p>

          <code class="format-help__code format-help__lines d-block mb-2">{{ sliderExample }}</code>
          <div class="format-help__lines mb-2"><FormattedText :text="sliderExample" /></div>

          <p>{{ t("sliderDevice") }}</p>

          <h3 class="text-title-medium mt-4">{{ t("rules") }}</h3>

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
            <li>{{ t("indentButtons") }}</li>
            <li>{{ t("titles") }}</li>
          </ul>
        </v-card-text>
      </v-card>
    </template>
  </v-dialog>
</template>

<script setup lang="ts">
  import { provideSliders } from "@/composables/useSliders.ts"
  import { FORMAT_COLORS, FORMAT_NAMES, FORMAT_SIZES, type FormatColor, type FormatCommand } from "@/utils/textFormat.ts"

  defineProps<{
    // The button above the note moves the checklist's entries (NoteFormatBar), which the help explains first
    movable?: boolean
  }>()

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
    code: { example: "${code}x = 1${/code}" },
    link: { value: "https://example.com", example: "${l:https://example.com}link${/l}" }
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
  const sliderTags = computed(() => `\${slider:${t("tagName")}/min/${t("tagDefault")}/max/${t("tagStep")}}${t("tagLabel")}\${/slider}`)
  const calcTags = computed(() => `\${calc:${t("tagFormula")}}\n\${calculate:${t("tagFormula")}}${t("tagFallback")}\${/calculate}`)
  const sliderExample = computed(() => `\${slider:x/1/4/12}\${calc:x} ${t("servings")}\${/slider}\n\${calc:500/4*x} ${t("flour")}\n\${calc:round(3/4*x)} ${t("eggs")}`)

  // The example's slider is its own, not one of the note being edited
  provideSliders(undefined, () => [sliderExample.value])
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
  "move": "Moving entries",
  "moveText": "Press the button with this icon above the note, then hold an entry anywhere and drag it: up or down to another place, sideways to another level. The pencil button goes back to editing.",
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
    "code": "Code",
    "link": "Link"
  },
  "colors": "Colors",
  "sizes": "Sizes",
  "separator": "Separator",
  "separatorText": "A line of three or more hyphens and nothing else, or a checklist entry like that, is shown as a line across the note.",
  "above": "Above",
  "below": "Below",
  "code": "Code",
  "codeText": "Code is shown as typed, in a font whose characters are all equally wide: tags and hyphens inside it stay text. When its two tags are alone on their lines, it is a box of its own with a Copy button.",
  "link": "Links",
  "linkText": "An address that starts with http:// or https:// is a link by itself. The link tags show another text for an address; the text may be formatted, but can't hold a slider, a calculation, a code box or another link. Links open in a new tab, or in the browser from the Android app. Hover over a link, or hold it on a phone, to see its address. The Link button creates one, and changes the one the cursor is in.",
  "linkSite": "When the text of a link names another site than its address, a message is shown instead of the text. The text may name the same site or the one above it: example.com for https://shop.example.com. File names such as readme.md may count as a site.",
  "slider": "Sliders and calculations",
  "sliderText": "A slider sets a number of the note. Its tag holds the number's name (letters, digits and _, starting with a letter), the smallest, the default and the largest value, and the step, which is 1 when left out, separated by slashes. Numbers take a decimal point. Text up to a closing tag on the same line is its label, which may hold formats and calculations. The slider takes a line of its own. The Slider button of the format bar creates one.",
  "calcText": "A calculation shows the result of a formula, which can use the sliders of the note by name: numbers, + - * / ^, parentheses, and round, floor, ceil, min, max and abs, with commas between arguments (round's second argument is the number of decimals). The result shows at most 2 decimals. Text up to a closing tag on the same line is shown instead when the formula fails, such as when it divides by zero.",
  "sliderExample": "For example:",
  "sliderDevice": "The value a slider is set to is kept on this device only. The Android widgets don't show sliders; their calculations use the default values.",
  "tagName": "name",
  "tagDefault": "default",
  "tagStep": "step",
  "tagLabel": "label",
  "tagFormula": "formula",
  "tagFallback": "error text",
  "servings": "servings",
  "flour": "g flour",
  "eggs": "eggs",
  "rules": "Rules",
  "combine": "Formats can be combined and put inside each other:",
  "lines": "A format can run over several lines.",
  "case": "Capital letters don't matter in the tags.",
  "unpaired": "A tag without its pair, or with a mistake in it, is shown as typed.",
  "buttons": "The buttons above the note put the tags around the selected text; pressing one again on the same text removes them. On a narrow screen they are in two menus, Text formatting and Special.",
  "codeButton": "The Code button makes a box of whole selected lines and inline code of anything else; inside code it takes the code away, and the other buttons do nothing there.",
  "indentButtons": "The Increase Indent and Decrease Indent buttons put two spaces at the start of the line with the cursor, or of every selected line, and take them away again. In a checklist they move the entry one level in or out, with everything below it.",
  "titles": "Titles aren't formatted."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Formázás",
  "close": "Bezárás",
  "move": "Elemek áthelyezése",
  "moveText": "Nyomja meg a jegyzet felett az ilyen ikonú gombot, majd tartson nyomva egy elemet bárhol, és húzza: fel vagy le másik helyre, oldalra másik szintre. A ceruza gombbal térhet vissza a szerkesztéshez.",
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
    "code": "Kód",
    "link": "Link"
  },
  "colors": "Színek",
  "sizes": "Méretek",
  "separator": "Elválasztó",
  "separatorText": "A csak három vagy több kötőjelből álló sor, vagy egy ilyen listaelem, vonalként jelenik meg a jegyzetben.",
  "above": "Fent",
  "below": "Lent",
  "code": "Kód",
  "codeText": "A kód úgy jelenik meg, ahogy begépelte, egyforma szélességű betűkkel: a benne lévő címkék és kötőjelek szövegek maradnak. Ha a két címkéje külön sorban áll, saját keretet kap Másolás gombbal.",
  "link": "Linkek",
  "linkText": "A http:// vagy https:// kezdetű cím magától is link. A link címkéivel más szöveg jeleníthető meg egy címhez; a szöveg formázható, de nem lehet benne csúszka, számítás, keretes kód vagy másik link. A linkek új lapon nyílnak meg, az Android-alkalmazásból pedig a böngészőben. A link címe akkor látszik, ha fölé viszi az egeret, vagy telefonon nyomva tartja. A Link gomb létrehoz egyet, vagy módosítja azt, amelyikben a kurzor áll.",
  "linkSite": "Ha a link szövege más oldalt nevez meg, mint a címe, a szöveg helyett egy üzenet jelenik meg. A szöveg megnevezheti ugyanazt az oldalt vagy a felette állót: https://shop.example.com esetén example.com. Az olyan fájlnevek, mint a readme.md, oldalnak számíthatnak.",
  "slider": "Csúszkák és számítások",
  "sliderText": "A csúszka a jegyzet egy számát állítja. A címkéjében perjelekkel elválasztva áll a szám neve (betűk, számjegyek és _, betűvel kezdve), a legkisebb, az alap- és a legnagyobb érték, valamint a lépésköz, amely elhagyva 1. A számokban tizedespont áll. Az ugyanabban a sorban lévő záró címkéig tartó szöveg a felirata, amelyben formázás és számítás is lehet. A csúszka saját sort kap. A formázósáv Csúszka gombjával is létrehozható.",
  "calcText": "A számítás egy képlet eredményét mutatja, amely név szerint használhatja a jegyzet csúszkáit: számok, + - * / ^, zárójelek, valamint round, floor, ceil, min, max és abs, az argumentumok között vesszővel (a round második argumentuma a tizedesjegyek száma). Az eredmény legfeljebb 2 tizedesjegyet mutat. Az ugyanabban a sorban lévő záró címkéig tartó szöveg jelenik meg helyette, ha a képlet hibás, például ha nullával oszt.",
  "sliderExample": "Például:",
  "sliderDevice": "A csúszka beállított értékét csak ez az eszköz őrzi meg. Az Android-widgetek nem mutatják a csúszkákat; a számításaik az alapértékeket használják.",
  "tagName": "név",
  "tagDefault": "alap",
  "tagStep": "lépés",
  "tagLabel": "felirat",
  "tagFormula": "képlet",
  "tagFallback": "hibaszöveg",
  "servings": "adag",
  "flour": "g liszt",
  "eggs": "tojás",
  "rules": "Szabályok",
  "combine": "A formátumok kombinálhatók és egymásba ágyazhatók:",
  "lines": "Egy formátum több soron át is tarthat.",
  "case": "A címkékben a kis- és nagybetű nem számít.",
  "unpaired": "A pár nélküli vagy hibás címke úgy jelenik meg, ahogy begépelte.",
  "buttons": "A jegyzet feletti gombok a kijelölt szöveg köré teszik a címkéket; ugyanazon a szövegen újra megnyomva eltávolítják őket. Keskeny képernyőn két menüben vannak: Szövegformázás és Speciális.",
  "codeButton": "A Kód gomb a teljes kijelölt sorokból keretes kódot, minden másból soron belüli kódot készít; kódon belül megszünteti a kódot, a többi gomb pedig ott nem csinál semmit.",
  "indentButtons": "A Behúzás növelése és csökkentése gomb két szóközt tesz annak a sornak az elejére, amelyikben a kurzor áll, vagy minden kijelölt sor elejére, illetve elveszi őket. Teendőlistában az elemet viszi egy szinttel beljebb vagy kijjebb, mindennel, ami alatta van.",
  "titles": "A címek nem formázhatók."
}
</i18n>
