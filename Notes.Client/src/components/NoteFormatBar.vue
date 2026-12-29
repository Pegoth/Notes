<template>
  <!-- The buttons and the menus don't take the focus (mousedown.prevent), so the text keeps its selection and a phone keeps its keyboard -->
  <div ref="bar" class="note-format-bar d-flex align-center px-2">
    <template v-for="item in buttons" :key="item.text">
      <v-menu v-if="item.options" :disabled="preview">
        <template #activator="{ props: menuProps }">
          <Tooltip location="bottom" :text="t(item.text)">
            <template #activator="{ props: tooltipProps }">
              <v-btn
                :aria-label="t(item.text)"
                density="comfortable"
                :disabled="preview"
                :icon="item.icon"
                size="small"
                variant="text"
                v-bind="mergeProps(menuProps, tooltipProps ?? {})"
                @mousedown.prevent
              />
            </template>
          </Tooltip>
        </template>

        <NoteFormatOptions :command="item.options" @select="emit('format', item.options, $event)" />
      </v-menu>

      <Tooltip v-else location="bottom" :text="t(item.text)">
        <template #activator="{ props: tooltipProps }">
          <v-btn
            :aria-label="t(item.text)"
            density="comfortable"
            :disabled="preview"
            :icon="item.icon"
            size="small"
            variant="text"
            v-bind="tooltipProps"
            @click="item.run"
            @mousedown.prevent
          />
        </template>
      </Tooltip>
    </template>

    <!-- Where the buttons don't all fit, the formats are in a menu for each group -->
    <v-menu v-for="group in menus" :key="group.text" :disabled="preview">
      <template #activator="{ props: menuProps }">
        <Tooltip location="bottom" :text="t(group.text)">
          <template #activator="{ props: tooltipProps }">
            <v-btn
              :aria-label="t(group.text)"
              class="note-format-bar__group"
              :disabled="preview"
              variant="text"
              v-bind="mergeProps(menuProps, tooltipProps ?? {})"
              @mousedown.prevent
            >
              <v-icon :icon="group.icon" size="20" />
              <v-icon icon="mdi-menu-down" size="16" />
            </v-btn>
          </template>
        </Tooltip>
      </template>

      <v-list density="compact" @mousedown.prevent>
        <template v-for="item in group.items" :key="item.text">
          <v-menu v-if="item.options" submenu>
            <template #activator="{ props: submenuProps }">
              <v-list-item append-icon="mdi-menu-right" :prepend-icon="item.icon" :title="t(item.text)" v-bind="submenuProps" />
            </template>

            <NoteFormatOptions :command="item.options" @select="emit('format', item.options, $event)" />
          </v-menu>

          <v-list-item v-else :prepend-icon="item.icon" :title="t(item.text)" @click="item.run" />
        </template>
      </v-list>
    </v-menu>

    <v-spacer />

    <Tooltip location="bottom" :text="preview ? t('edit') : previewText">
      <template #activator="{ props: tooltipProps }">
        <v-btn
          :aria-label="previewText"
          :aria-pressed="preview"
          density="comfortable"
          :icon="preview ? 'mdi-pencil-outline' : (movable ? 'mdi-cursor-move' : 'mdi-eye-outline')"
          size="small"
          variant="text"
          v-bind="tooltipProps"
          @click="preview = !preview"
        />
      </template>
    </Tooltip>

    <FormatHelpDialog :movable="movable">
      <template #activator="{ props: dialogProps }">
        <Tooltip location="bottom" :text="t('help')">
          <template #activator="{ props: tooltipProps }">
            <v-btn
              :aria-label="t('help')"
              density="comfortable"
              icon="mdi-help-circle-outline"
              size="small"
              variant="text"
              v-bind="mergeProps(dialogProps, tooltipProps ?? {})"
            />
          </template>
        </Tooltip>
      </template>
    </FormatHelpDialog>
  </div>
</template>

<script setup lang="ts">
  import type { FormatCommand } from "@/utils/textFormat.ts"
  import { useElementSize } from "@vueuse/core"
  import { mergeProps } from "vue"

  interface BarItem {
    // The key of its name in the messages
    text: string
    icon: string
    run?: () => void
    // It opens a list of the format's values instead
    options?: "color" | "size"
  }

  // The width of an icon button (small and comfortable), in pixels
  const BUTTON_WIDTH = 28
  // The preview and the help, which are always at the end of the bar
  const FIXED_BUTTONS = 2

  const props = defineProps<{
    // The preview also moves the checklist's entries
    movable?: boolean
  }>()

  const emit = defineEmits<{
    // A format button or a colour or size from the menus; value is the colour name or the size level
    format: [command: FormatCommand, value?: string]
    // The buttons that indent (in) or unindent (out) the lines of a text, or a checklist entry
    indent: [direction: "in" | "out"]
    // The link button, which opens the link dialog
    link: []
    // The slider button, which opens the slider creator
    slider: []
    // The table button, which makes a table, or opens or switches the one at the caret
    table: []
  }>()

  // The editor shows the formatted note instead of the text fields; the format buttons are off meanwhile
  const preview = defineModel<boolean>("preview", { required: true })

  // Never in a menu: a phone's keyboard has no Tab
  const indents: BarItem[] = [
    { text: "indent", icon: "mdi-format-indent-increase", run: () => emit("indent", "in") },
    { text: "outdent", icon: "mdi-format-indent-decrease", run: () => emit("indent", "out") }
  ]

  const groups: { text: string, icon: string, items: BarItem[] }[] = [
    {
      text: "textFormatting",
      icon: "mdi-format-text",
      items: [
        { text: "bold", icon: "mdi-format-bold", run: () => emit("format", "bold") },
        { text: "italic", icon: "mdi-format-italic", run: () => emit("format", "italic") },
        { text: "underline", icon: "mdi-format-underline", run: () => emit("format", "underline") },
        { text: "color", icon: "mdi-palette-outline", options: "color" },
        { text: "size", icon: "mdi-format-size", options: "size" },
        { text: "power", icon: "mdi-format-superscript", run: () => emit("format", "power") },
        { text: "subscript", icon: "mdi-format-subscript", run: () => emit("format", "subscript") }
      ]
    },
    {
      text: "special",
      icon: "mdi-puzzle-outline",
      items: [
        { text: "code", icon: "mdi-code-braces", run: () => emit("format", "code") },
        { text: "link", icon: "mdi-link-variant", run: () => emit("link") },
        { text: "slider", icon: "mdi-tune-variant", run: () => emit("slider") },
        { text: "table", icon: "mdi-table", run: () => emit("table") }
      ]
    }
  ]

  const allButtons = [...indents, ...groups.flatMap(group => group.items)]

  const { t } = useI18n()
  // Without the padding
  const { width } = useElementSize(useTemplateRef("bar"))

  const fits = computed(() => width.value >= (allButtons.length + FIXED_BUTTONS) * BUTTON_WIDTH)
  const buttons = computed(() => fits.value ? allButtons : indents)
  const menus = computed(() => fits.value ? [] : groups)
  const previewText = computed(() => props.movable ? t("previewMove") : t("preview"))
</script>

<style scoped>
  .note-format-bar {
    min-height: 40px;
  }

  /* As tall as the icon buttons, with room for the arrow */
  .note-format-bar__group {
    height: 28px;
    min-width: 0;
    padding: 0 4px;
  }
</style>

<i18n lang="json" locale="en">
{
  "indent": "Increase Indent",
  "outdent": "Decrease Indent",
  "textFormatting": "Text formatting",
  "special": "Special",
  "bold": "Bold",
  "italic": "Italic",
  "underline": "Underline",
  "color": "Color",
  "size": "Size",
  "power": "Superscript",
  "subscript": "Subscript",
  "code": "Code",
  "link": "Link",
  "slider": "Slider",
  "table": "Table",
  "preview": "Preview",
  "previewMove": "Move entries and preview",
  "edit": "Edit",
  "help": "Formatting help"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "indent": "Behúzás növelése",
  "outdent": "Behúzás csökkentése",
  "textFormatting": "Szövegformázás",
  "special": "Speciális",
  "bold": "Félkövér",
  "italic": "Dőlt",
  "underline": "Aláhúzott",
  "color": "Szín",
  "size": "Méret",
  "power": "Felső index",
  "subscript": "Alsó index",
  "code": "Kód",
  "link": "Link",
  "slider": "Csúszka",
  "table": "Táblázat",
  "preview": "Előnézet",
  "previewMove": "Elemek áthelyezése és előnézet",
  "edit": "Szerkesztés",
  "help": "Formázási súgó"
}
</i18n>
