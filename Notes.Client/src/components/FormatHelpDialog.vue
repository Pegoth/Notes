<template>
  <v-dialog max-width="100%" scrollable width="640px">
    <template #activator="{ props: activatorProps }">
      <slot name="activator" :props="activatorProps" />
    </template>

    <template #default="{ isActive }">
      <v-card>
        <v-toolbar :title="t('title')">
          <template #append>
            <Tooltip location="bottom" :text="t('list')">
              <template #activator="{ props: tooltipProps }">
                <v-btn :aria-label="t('list')" icon="mdi-format-list-bulleted" v-bind="tooltipProps" @click="goTo('list')" />
              </template>
            </Tooltip>

            <v-btn :aria-label="t('close')" icon="mdi-close" @click="isActive.value = false" />
          </template>
        </v-toolbar>

        <!-- The tags are code, never messages: vue-i18n would read their braces as placeholders -->
        <v-card-text ref="content" class="format-help">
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

          <p>{{ t("intro") }}</p>

          <h3 class="text-title-medium mt-4" data-topic="list" tabindex="-1">{{ t("list") }}</h3>

          <ul class="format-help__list mb-4">
            <li v-for="{ topic, name, code } in topics" :key="topic">
              <button class="format-help__link" type="button" @click="goTo(topic)">{{ name }}</button>
              <code v-if="code" class="format-help__code text-medium-emphasis">{{ code }}</code>
            </li>
          </ul>

          <!-- Two columns, with the example under the name, so the table fits a phone -->
          <v-table density="compact">
            <thead>
              <tr>
                <th>{{ t("format") }}</th>
                <th>{{ t("tags") }}</th>
              </tr>
            </thead>

            <tbody>
              <tr v-for="row in rows" :key="row.command" :data-topic="row.command" tabindex="-1">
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

          <h3 class="text-title-medium mt-4" data-topic="separator" tabindex="-1">{{ t("separator") }}</h3>

          <p class="mb-2">{{ t("separatorText") }}</p>

          <div class="d-flex align-center ga-4">
            <code class="format-help__code format-help__lines">{{ separatorExample }}</code>
            →
            <div class="format-help__lines flex-grow-1"><FormattedText :text="separatorExample" /></div>
          </div>

          <h3 class="text-title-medium mt-4" data-topic="codeBox" tabindex="-1">{{ t("code") }}</h3>

          <p class="mb-2">{{ t("codeText") }}</p>

          <!-- Above each other: a code line is too long to share the width on a phone -->
          <code class="format-help__code format-help__lines d-block mb-2">{{ codeExample }}</code>
          <div class="format-help__lines"><FormattedText :text="codeExample" /></div>

          <h3 class="text-title-medium mt-4" data-topic="links" tabindex="-1">{{ t("link") }}</h3>

          <p class="mb-2">{{ t("linkText") }}</p>
          <p>{{ t("linkSite") }}</p>

          <h3 class="text-title-medium mt-4" data-topic="tick" tabindex="-1">{{ t("tick") }}</h3>

          <p class="mb-2">{{ t("tickText") }}</p>

          <code class="format-help__code format-help__lines d-block mb-2">{{ tickExample }}</code>
          <div class="format-help__lines"><FormattedText :text="tickExample" /></div>

          <h3 class="text-title-medium mt-4" data-topic="table" tabindex="-1">{{ t("table") }}</h3>

          <p class="mb-2">{{ t("tableText", PIPES) }}</p>

          <code class="format-help__code format-help__table d-block mb-2">{{ tableExample }}</code>
          <div class="format-help__lines mb-2"><FormattedText :text="tableExample" /></div>

          <p class="mb-2">{{ t("tableLines") }}</p>
          <p class="mb-2">{{ t("tableButton", PIPES) }}</p>
          <p>{{ t("tableWidgets") }}</p>

          <h3 class="text-title-medium mt-4" data-topic="tableOptions" tabindex="-1">{{ t("tableOptions") }}</h3>

          <p class="mb-2">
            {{ t("tableOptionsText") }}
            <code class="format-help__code">{{ optionTags }}</code>
          </p>

          <dl class="format-help__options mb-2">
            <template v-for="option in TABLE_OPTIONS" :key="option">
              <dt><code class="format-help__code">{{ option }}</code></dt>
              <dd>{{ t(`options.${option}`) }}</dd>
            </template>
          </dl>

          <div class="d-flex flex-wrap ga-6">
            <div v-for="look in TABLE_LOOKS" :key="look">
              <code class="format-help__code d-block mb-1">{{ lookTag(look) }}</code>
              <div class="format-help__lines"><FormattedText :text="lookExample(look)" /></div>
            </div>
          </div>

          <h3 class="text-title-medium mt-4" data-topic="tableAlign" tabindex="-1">{{ t("tableAlign") }}</h3>

          <p class="mb-2">{{ t("tableAlignText") }}</p>

          <dl class="format-help__options mb-2">
            <template v-for="(ruler, align) in ALIGNS" :key="align">
              <dt><code class="format-help__code">{{ ruler }}</code></dt>
              <dd>{{ t(`aligns.${align}`) }}</dd>
            </template>
          </dl>

          <code class="format-help__code format-help__table d-block mb-2">{{ alignExample }}</code>
          <div class="format-help__lines"><FormattedText :text="alignExample" /></div>

          <h3 class="text-title-medium mt-4" data-topic="tableMerge" tabindex="-1">{{ t("tableMerge") }}</h3>

          <p class="mb-2">{{ t("tableMergeText", PIPES) }}</p>

          <code class="format-help__code format-help__table d-block mb-2">{{ mergeExample }}</code>
          <div class="format-help__lines"><FormattedText :text="mergeExample" /></div>

          <h3 class="text-title-medium mt-4" data-topic="tableCalc" tabindex="-1">{{ t("tableCalc") }}</h3>

          <p class="mb-2">{{ t("tableCalcText") }}</p>

          <code class="format-help__code format-help__table d-block mb-2">{{ tableCalcExample }}</code>
          <div class="format-help__lines mb-2"><FormattedText :text="tableCalcExample" /></div>

          <p>{{ t("tableNumbers") }}</p>

          <h3 class="text-title-medium mt-4" data-topic="slider" tabindex="-1">{{ t("slider") }}</h3>

          <p class="mb-2">{{ t("sliderText") }}</p>

          <code class="format-help__code format-help__lines d-block mb-2">{{ sliderTags }}</code>

          <p>{{ t("sliderDevice") }}</p>

          <h3 class="text-title-medium mt-4" data-topic="calc" tabindex="-1">{{ t("calc") }}</h3>

          <p class="mb-2">{{ t("calcText") }}</p>

          <code class="format-help__code format-help__lines d-block mb-2">{{ calcTags }}</code>

          <p class="mb-2">{{ t("sliderExample") }}</p>

          <code class="format-help__code format-help__lines d-block mb-2">{{ sliderExample }}</code>
          <div class="format-help__lines"><FormattedText :text="sliderExample" /></div>

          <h3 class="text-title-medium mt-4" data-topic="calcFormat" tabindex="-1">{{ t("calcFormat") }}</h3>

          <p class="mb-2">{{ t("calcFormatText") }}</p>

          <dl class="format-help__options">
            <template v-for="calculation in calcFormats" :key="calculation">
              <dt><code class="format-help__code">{{ calculation }}</code></dt>
              <dd><FormattedText :text="calculation" /></dd>
            </template>
          </dl>

          <h3 class="text-title-medium mt-4" data-topic="rules" tabindex="-1">{{ t("rules") }}</h3>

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
  import { unrefElement } from "@vueuse/core"
  import { provideSliders } from "@/composables/useSliders.ts"
  import { TABLE_LOOKS, type TableAlign, type TableLook } from "@/utils/tableFormat.ts"
  import { FORMAT_COLORS, FORMAT_NAMES, FORMAT_SIZES, type FormatColor, type FormatCommand } from "@/utils/textFormat.ts"

  defineProps<{
    // The button above the note moves the checklist's entries (NoteFormatBar), which the help explains first
    movable?: boolean
  }>()

  const { t } = useI18n()

  // #region The list of commands
  // The basic formats are rows of the table, the others have a heading; code and links have both, and the heading says more
  const topics = computed(() => [
    ...rows.map(({ command, name }) => ({ topic: { code: "codeBox", link: "links" }[command as string] ?? command, name: t(`commands.${command}`), code: `\${${name}}` })),
    ...Object.entries(OTHER_TOPICS).map(([topic, code]) => ({ topic, name: t(topic), code }))
  ])

  const content = useTemplateRef("content")

  // Goes to the explanation of a command. It gets the focus too, so that the keyboard and screen readers go on there, and the style marks it for a moment.
  function goTo(topic: string) {
    const target = (unrefElement(content) as HTMLElement | undefined)?.querySelector<HTMLElement>(`[data-topic="${CSS.escape(topic)}"]`)
    target?.scrollIntoView({ block: "start" })
    target?.focus({ preventScroll: true })
  }
  // #endregion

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
      name: short,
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

  // Those below the table, in their order, with what is typed for them
  const OTHER_TOPICS = {
    separator: "---",
    tick: "[ ]",
    table: "${table}",
    tableOptions: "${table:rows}",
    tableAlign: ":---:",
    tableMerge: "a || b | <",
    tableCalc: "sum(above)",
    slider: "${slider}",
    calc: "${calc}",
    calcFormat: "${calc:x:0.00}",
    rules: ""
  }

  // #region Tick boxes and tables
  // vue-i18n would read a pipe in a message as the start of its plural
  const PIPES = { pipe: "|", double: "||", escaped: String.raw`\|` }
  const TABLE_OPTIONS = ["grid", "rows", "stripes", "full", "fit", "scroll", "wrap", "sortable"]
  const ALIGNS: Record<TableAlign, string> = { left: "---", center: ":---:", right: "---:" }
  const optionTags = "${table:rows/fit/sortable}"
  const tickExample = computed(() => `[ ] ${t("callBank")}\n[x] ${t("buyMilk")}\n\\[ \\] ${t("noBox")}`)

  // As one would type it: the columns below each other
  function typedTable(tag: string, rows: string[][]): string {
    const widths = rows.reduce<number[]>((widths, row) => row.length > 1 ? row.map((cell, column) => Math.max(cell.length, widths[column] ?? 0)) : widths, [])
    return [tag, ...rows.map(row => row.map((cell, column) => row.length > 1 ? cell.padEnd(widths[column]!) : cell).join(" | ").trimEnd()), "${/table}"].join("\n")
  }

  const header = computed(() => [t("item"), t("quantity"), t("price")])
  const tableExample = computed(() => typedTable("${table}", [header.value, ["---"], [t("milk"), "2", "450"], [t("bread"), "1", "620"]]))
  const lookTag = (look: TableLook) => `\${table:${look}}`
  const lookExample = (look: TableLook) => typedTable(lookTag(look), [header.value.slice(0, 2), ["---"], [t("milk"), "2"], [t("bread"), "1"], [t("butter"), "10"]])
  const alignExample = computed(() => typedTable("${table}", [header.value, Object.values(ALIGNS), [t("milk"), "2", "450"], [t("bread"), "10", "1620"]]))
  // The first line between the cells is the header column's, in every row, so the columns stay below each other
  const mergeExample = computed(() => typedTable("${table}", [[t("team"), "2025", "2026", "<"], ["---"], ["Anna", "5", "6", "7"], ["^", "8", "<", "9"], ["Eve", "1", "2", "3"]]).replaceAll(/^([^|\n]*) \| /gm, "$1 || "))
  const tableCalcExample = computed(() => {
    const product = `\${calc:[${t("quantity")}]*[${t("price")}]}`
    return typedTable("${table}", [
      [...header.value, t("total")],
      ["---"],
      [t("milk"), "2", "450", product],
      [t("bread"), "1", "620", product],
      ["---"],
      [t("total"), "${calc:sum(above)}", "", "${calc:sum(above):#,##0}"]
    ])
  })
  // #endregion

  const calcFormats = ["${calc:1234.5}", "${calc:1234.5:0}", "${calc:1234.5:0.00}", "${calc:1234.5:0.0##}", "${calc:1234.5:#,##0.00}", "${calc:7:00}"]

  // The example's slider is its own, not one of the note being edited
  provideSliders(undefined, () => [sliderExample.value])
</script>

<style scoped>
  .format-help__code {
    font-family: var(--mono-font);
    font-size: 0.875em;
    white-space: nowrap;
  }

  td .format-help__code {
    display: block;
  }

  .format-help__lines {
    white-space: pre-wrap;
  }

  /* The columns have to stay below each other */
  .format-help__table {
    overflow-x: auto;
    white-space: pre;
  }

  .format-help__list {
    column-gap: 16px;
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(250px, 1fr));
    list-style: none;
    padding: 0;
  }

  .format-help__list > li {
    align-items: baseline;
    display: flex;
    gap: 8px;
  }

  .format-help__link {
    background: none;
    border: 0;
    color: rgb(var(--v-theme-primary));
    cursor: pointer;
    font: inherit;
    padding: 2px 0;
    text-align: start;
    text-decoration: underline;
  }

  .format-help__link:focus-visible {
    outline: 2px solid currentcolor;
  }

  .format-help__options {
    display: grid;
    gap: 4px 16px;
    grid-template-columns: auto 1fr;
  }

  /* What a click in the list went to */
  [data-topic] {
    outline: none;
    scroll-margin-top: 8px;
  }

  [data-topic]:focus {
    animation: format-help-target 1.5s ease-out;
  }

  @keyframes format-help-target {
    from {
      background-color: rgba(var(--v-theme-primary), 0.3);
    }
  }

  @media (prefers-reduced-motion: no-preference) {
    .format-help {
      scroll-behavior: smooth;
    }
  }

  .format-help__rules {
    padding-inline-start: 20px;
  }
</style>

<i18n lang="json" locale="en">
{
  "title": "Formatting",
  "close": "Close",
  "list": "List of commands",
  "move": "Moving entries",
  "moveText": "Press the button with this icon above the note, then hold an entry anywhere and drag it: up or down to another place, sideways to another level. The pencil button goes back to editing.",
  "intro": "Put text between an opening and a closing tag to format it. The note's cards, its preview and the Android widgets show it formatted; the editor shows the tags, and tables as grids.",
  "format": "Format",
  "tags": "Tags",
  "commands": {
    "bold": "Bold",
    "italic": "Italic",
    "underline": "Underline",
    "color": "Color",
    "size": "Size",
    "power": "Superscript",
    "subscript": "Subscript",
    "code": "Code",
    "link": "Link"
  },
  "colors": "Colors",
  "sizes": "Sizes (1 is normal)",
  "separator": "Separator",
  "separatorText": "A line of three or more hyphens and nothing else, or a checklist entry like that, is shown as a line across the note.",
  "above": "Above",
  "below": "Below",
  "code": "Code",
  "codeText": "Code is shown as typed, in a font whose characters are all equally wide: tags, hyphens and tick boxes inside it stay text. When its two tags are alone on their lines, it is a box of its own with a Copy button.",
  "link": "Links",
  "linkText": "An address that starts with http:// or https:// is a link by itself. The link tags show another text for an address; the text may be formatted, but can't hold a slider, a calculation, a code box, a tick box or another link. Links open in a new tab, or in the browser from the Android app. Hover over a link, or hold it on a phone, to see its address. The Link button creates one, and changes the one the cursor is in.",
  "linkSite": "When the text of a link names another site than its address, a message is shown instead of the text. The text may name the same site or the one above it: example.com for https://shop.example.com. File names such as readme.md may count as a site.",
  "tick": "Tick boxes",
  "tickText": "[ ] is a tick box anywhere in a text, a checklist entry or a table, and [x] is a ticked one. A click on it in the note's card, a checklist or the preview changes the text. In code, links and titles they stay as typed. For the characters themselves, put a backslash before both brackets.",
  "callBank": "Call the bank",
  "buyMilk": "Buy milk",
  "noBox": "is no tick box",
  "table": "Tables",
  "tableText": "A table is between two tags, each alone on its line. Every line between them is a row, with {pipe} between its cells; write {escaped} for this character in a cell. All formats, links, tick boxes and calculations work in the cells, but no sliders and code boxes.",
  "tableLines": "A line of hyphens below the first row makes that row the header. Further down it draws a line across the table, for example above the totals. A table without such a line below its first row has no header.",
  "tableButton": "The Table button makes a table of the selected lines (with tabs, semicolons or {pipe} between the cells), or an empty one. In a text note it is then a grid between the lines: Tab, Enter and the arrow keys go from cell to cell, cells copied from a spreadsheet can be pasted, and the bar above it changes rows, columns, cells and options. In a table the button switches all tables of the note to text with tags, and they stay so until you switch them back. In checklists the button opens the same grid in a dialog. The table editor in Settings → This device can be that dialog in text notes too, or be disabled: tables are then only edited as text, and the button puts in the tags.",
  "tableWidgets": "The Android widgets show a table as text with its columns lined up, and leave out what doesn't fit.",
  "tableOptions": "Table options",
  "tableOptionsText": "Options follow the tag's name, separated by slashes, in any order:",
  "options": {
    "grid": "lines around every cell (default)",
    "rows": "lines between the rows only",
    "stripes": "every second row is shaded",
    "full": "the table is as wide as the note (default)",
    "fit": "the table is only as wide as its cells",
    "scroll": "a table that is wider than the note scrolls sideways (default)",
    "wrap": "long texts are wrapped instead",
    "sortable": "a click on a header sorts the rows up, then down, then back as typed; the note itself doesn't change, and rows stay between their lines across, so totals stay at the end"
  },
  "tableAlign": "Alignment in tables",
  "tableAlignText": "The line below the header may have a part for every column, with colons that align it:",
  "aligns": {
    "left": "left (default)",
    "center": "center",
    "right": "right"
  },
  "tableMerge": "Header column and merged cells",
  "tableMergeText": "{double} after the first cell of the first row makes the first column a header, with or without a header row. A cell that is only < is merged with the one on its left, and one that is only ^ with the one above; with a backslash before them they are characters. The bar above the grid has buttons for all this. Rows that a merged cell joins stay together when the table is sorted, and sums count the cell once.",
  "team": "Team",
  "tableCalc": "Calculating in tables",
  "tableCalcText": "In a table, a calculation can use the other cells: [Price] is the number under that header in the same row, and [3] the one in the third column. sum, avg, count, min and max take all cells above, up to the next line across, or left: sum(above), avg(left).",
  "tableNumbers": "The numbers in the cells may have a unit or a currency, spaces between thousands, and a decimal point or comma; so 1,234 is a bit more than one. For sum, avg, count, min and max, cells with other texts don't count. A number that can't be read, such as 1,234.50, gives a calculation error.",
  "item": "Item",
  "quantity": "Qty",
  "price": "Price",
  "total": "Total",
  "milk": "Milk",
  "bread": "Bread",
  "butter": "Butter",
  "slider": "Sliders",
  "sliderText": "A slider sets a number of the note. Its tag holds the number's name (letters, digits and _, starting with a letter), the smallest, the default and the largest value, and the step, which is 1 when left out, separated by slashes. Numbers take a decimal point. Text up to a closing tag on the same line is its label, which may hold formats and calculations. The slider takes a line of its own. The Slider button of the format bar creates one.",
  "calc": "Calculations",
  "calcText": "A calculation shows the result of a formula, which can use the sliders of the note by name: numbers, + - * / ^, parentheses, and round, floor, ceil, abs, min, max, sum, avg and count, with commas between arguments (round's second argument is the number of decimals). The result shows at most 2 decimals, unless a number format follows. Text up to a closing tag on the same line is shown instead when the formula fails, such as when it divides by zero.",
  "sliderExample": "For example:",
  "sliderDevice": "The value a slider is set to is kept on this device only. The Android widgets don't show sliders; their calculations use the default values.",
  "calcFormat": "Number format of calculations",
  "calcFormatText": "A colon after the formula starts the format of its result: 0 is a digit that is always shown, # one that is shown only when it is needed, the point is where the decimals start, and a comma between the digits separates thousands. The format is typed like this in every language, and the result has the separators of the language.",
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
  "list": "Parancsok listája",
  "move": "Elemek áthelyezése",
  "moveText": "Nyomja meg a jegyzet felett az ilyen ikonú gombot, majd tartson nyomva egy elemet bárhol, és húzza: fel vagy le másik helyre, oldalra másik szintre. A ceruza gombbal térhet vissza a szerkesztéshez.",
  "intro": "A szöveg formázásához tegye egy nyitó és egy záró címke közé. A jegyzet kártyái, előnézete és az Android-widgetek formázva mutatják; a szerkesztő a címkéket mutatja, a táblázatokat pedig rácsként.",
  "format": "Formátum",
  "tags": "Címkék",
  "commands": {
    "bold": "Félkövér",
    "italic": "Dőlt",
    "underline": "Aláhúzott",
    "color": "Szín",
    "size": "Méret",
    "power": "Felső index",
    "subscript": "Alsó index",
    "code": "Kód",
    "link": "Link"
  },
  "colors": "Színek",
  "sizes": "Méretek (az 1 a normál)",
  "separator": "Elválasztó",
  "separatorText": "A csak három vagy több kötőjelből álló sor, vagy egy ilyen listaelem, vonalként jelenik meg a jegyzetben.",
  "above": "Fent",
  "below": "Lent",
  "code": "Kód",
  "codeText": "A kód úgy jelenik meg, ahogy begépelte, egyforma szélességű betűkkel: a benne lévő címkék, kötőjelek és jelölőnégyzetek szövegek maradnak. Ha a két címkéje külön sorban áll, saját keretet kap Másolás gombbal.",
  "link": "Linkek",
  "linkText": "A http:// vagy https:// kezdetű cím magától is link. A link címkéivel más szöveg jeleníthető meg egy címhez; a szöveg formázható, de nem lehet benne csúszka, számítás, keretes kód, jelölőnégyzet vagy másik link. A linkek új lapon nyílnak meg, az Android-alkalmazásból pedig a böngészőben. A link címe akkor látszik, ha fölé viszi az egeret, vagy telefonon nyomva tartja. A Link gomb létrehoz egyet, vagy módosítja azt, amelyikben a kurzor áll.",
  "linkSite": "Ha a link szövege más oldalt nevez meg, mint a címe, a szöveg helyett egy üzenet jelenik meg. A szöveg megnevezheti ugyanazt az oldalt vagy a felette állót: https://shop.example.com esetén example.com. Az olyan fájlnevek, mint a readme.md, oldalnak számíthatnak.",
  "tick": "Jelölőnégyzetek",
  "tickText": "A [ ] bárhol jelölőnégyzet egy szövegben, listaelemben vagy táblázatban, az [x] pedig egy kipipált. Ha a jegyzet kártyáján, egy teendőlistában vagy az előnézetben rákattint, a szöveg változik meg. Kódban, linkekben és címekben úgy maradnak, ahogy begépelte. Ha magukat a karaktereket szeretné látni, tegyen fordított perjelet mindkét zárójel elé.",
  "callBank": "Felhívni a bankot",
  "buyMilk": "Tejet venni",
  "noBox": "nem jelölőnégyzet",
  "table": "Táblázatok",
  "tableText": "A táblázat két címke között áll, amelyek külön sorban vannak. Közöttük minden sor a táblázat egy sora, a cellái között {pipe} jellel; ha egy cellában erre a karakterre van szükség, írja így: {escaped}. A cellákban minden formátum, link, jelölőnégyzet és számítás működik, csúszka és keretes kód azonban nem lehet bennük.",
  "tableLines": "Az első sor alatti, kötőjelekből álló sor fejléccé teszi az első sort. Lejjebb vonalat húz a táblázatba, például az összesítés fölé. Ha az első sor alatt nincs ilyen sor, a táblázatnak nincs fejléce.",
  "tableButton": "A Táblázat gomb a kijelölt sorokból készít táblázatot (a cellák között tabulátorral, pontosvesszővel vagy {pipe} jellel), vagy egy üreset szúr be. Szöveges jegyzetben ez egy rács a sorok között: a Tab, az Enter és a nyilak visznek celláról cellára, táblázatkezelőből másolt cellák is beilleszthetők, a felette lévő sáv pedig a sorokat, az oszlopokat, a cellákat és a beállításokat módosítja. Táblázatban a gomb a jegyzet összes táblázatát címkékkel írt szöveggé váltja, és azok így maradnak, amíg vissza nem váltja őket. Teendőlistában a gomb ugyanezt a rácsot párbeszédablakban nyitja meg. A Beállítások → Ez az eszköz oldalon a táblázatszerkesztő szöveges jegyzetben is lehet ez a párbeszédablak, vagy kikapcsolható: ekkor a táblázatok csak szövegként szerkeszthetők, és a gomb a címkéket szúrja be.",
  "tableWidgets": "Az Android-widgetek egymás alá igazított oszlopokkal, szövegként mutatják a táblázatot, és elhagyják, ami nem fér ki.",
  "tableOptions": "Táblázat beállításai",
  "tableOptionsText": "A beállítások a címke neve után állnak, perjelekkel elválasztva, bármilyen sorrendben:",
  "options": {
    "grid": "vonalak minden cella körül (alapértelmezett)",
    "rows": "vonalak csak a sorok között",
    "stripes": "minden második sor árnyékolt",
    "full": "a táblázat olyan széles, mint a jegyzet (alapértelmezett)",
    "fit": "a táblázat csak olyan széles, mint a cellái",
    "scroll": "a jegyzetnél szélesebb táblázat oldalra görgethető (alapértelmezett)",
    "wrap": "helyette a hosszú szövegek több sorba törnek",
    "sortable": "a fejlécre kattintva a sorok növekvő, majd csökkenő sorrendbe, végül vissza az eredetibe kerülnek; maga a jegyzet nem változik, és a sorok a vonalak között maradnak, így az összesítés a végén marad"
  },
  "tableAlign": "Igazítás táblázatban",
  "tableAlignText": "A fejléc alatti sorban minden oszlopnak lehet egy része, amelyet kettőspontok igazítanak:",
  "aligns": {
    "left": "balra (alapértelmezett)",
    "center": "középre",
    "right": "jobbra"
  },
  "tableMerge": "Fejlécoszlop és egyesített cellák",
  "tableMergeText": "Az első sor első cellája után álló {double} fejléccé teszi az első oszlopot, akár van fejlécsor, akár nincs. Az a cella, amelyben csak < áll, a balra lévővel egyesül, amelyben csak ^, az a felette lévővel; fordított perjellel előttük egyszerű karakterek. A rács feletti sávon mindezekhez van gomb. Rendezéskor együtt maradnak azok a sorok, amelyeket egyesített cella köt össze, az összegzés pedig egyszer számolja a cellát.",
  "team": "Csapat",
  "tableCalc": "Számítás táblázatban",
  "tableCalcText": "Táblázatban a számítás a többi cellát is használhatja: az [Ár] az azonos sorban, az ilyen fejléc alatt lévő szám, a [3] pedig a harmadik oszlopé. A sum, avg, count, min és max az összes felette lévő cellát veszi a legközelebbi vonalig, vagy a balra lévőket: sum(above), avg(left).",
  "tableNumbers": "A cellákban lévő számokhoz tartozhat mértékegység vagy pénznem, szóköz az ezresek között, valamint tizedespont vagy tizedesvessző; az 1,234 tehát egy egész kétszázharmincnégy ezred. A sum, avg, count, min és max a más szöveget tartalmazó cellákat kihagyja. A nem olvasható szám, például az 1,234.50, számítási hibát ad.",
  "item": "Tétel",
  "quantity": "Db",
  "price": "Ár",
  "total": "Összesen",
  "milk": "Tej",
  "bread": "Kenyér",
  "butter": "Vaj",
  "slider": "Csúszkák",
  "sliderText": "A csúszka a jegyzet egy számát állítja. A címkéjében perjelekkel elválasztva áll a szám neve (betűk, számjegyek és _, betűvel kezdve), a legkisebb, az alap- és a legnagyobb érték, valamint a lépésköz, amely elhagyva 1. A számokban tizedespont áll. Az ugyanabban a sorban lévő záró címkéig tartó szöveg a felirata, amelyben formázás és számítás is lehet. A csúszka saját sort kap. A formázósáv Csúszka gombjával is létrehozható.",
  "calc": "Számítások",
  "calcText": "A számítás egy képlet eredményét mutatja, amely név szerint használhatja a jegyzet csúszkáit: számok, + - * / ^, zárójelek, valamint round, floor, ceil, abs, min, max, sum, avg és count, az argumentumok között vesszővel (a round második argumentuma a tizedesjegyek száma). Az eredmény legfeljebb 2 tizedesjegyet mutat, ha nem követi számformátum. Az ugyanabban a sorban lévő záró címkéig tartó szöveg jelenik meg helyette, ha a képlet hibás, például ha nullával oszt.",
  "sliderExample": "Például:",
  "sliderDevice": "A csúszka beállított értékét csak ez az eszköz őrzi meg. Az Android-widgetek nem mutatják a csúszkákat; a számításaik az alapértékeket használják.",
  "calcFormat": "Számítások számformátuma",
  "calcFormatText": "A képlet után egy kettőspont kezdi az eredmény formátumát: a 0 mindig megjelenő számjegy, a # csak akkor jelenik meg, ha szükség van rá, a pontnál kezdődnek a tizedesek, a számjegyek közötti vessző pedig az ezreseket választja el. A formátumot minden nyelven így kell megadni, az eredmény a nyelv elválasztóit kapja.",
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
