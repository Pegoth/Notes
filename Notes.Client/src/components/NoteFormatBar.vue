<template>
  <!-- The buttons don't take the focus (mousedown.prevent), so the text keeps its selection and a phone keeps its keyboard -->
  <div class="note-format-bar d-flex align-center px-2">
    <!-- On a phone they don't all fit, so they scroll sideways; the preview and the help stay in place -->
    <div class="note-format-bar__formats d-flex align-center flex-grow-1">
      <Tooltip v-for="button in leading" :key="button.command" location="bottom" :text="t(button.command)">
        <template #activator="{ props: tooltipProps }">
          <v-btn
            :aria-label="t(button.command)"
            density="comfortable"
            :disabled="preview"
            :icon="button.icon"
            size="small"
            variant="text"
            v-bind="tooltipProps"
            @click="emit('format', button.command)"
            @mousedown.prevent
          />
        </template>
      </Tooltip>

      <v-menu :disabled="preview">
        <template #activator="{ props: menuProps }">
          <Tooltip location="bottom" :text="t('color')">
            <template #activator="{ props: tooltipProps }">
              <v-btn
                :aria-label="t('color')"
                density="comfortable"
                :disabled="preview"
                icon="mdi-palette-outline"
                size="small"
                variant="text"
                v-bind="mergeProps(menuProps, tooltipProps ?? {})"
                @mousedown.prevent
              />
            </template>
          </Tooltip>
        </template>

        <v-list density="compact">
          <v-list-item v-for="name in colorNames" :key="name" :title="t(`colors.${name}`)" @click="emit('format', 'color', name)">
            <template #prepend>
              <v-icon :color="FORMAT_COLORS[name][theme.current.value.dark ? 'dark' : 'light']" icon="mdi-circle" />
            </template>
          </v-list-item>
        </v-list>
      </v-menu>

      <v-menu :disabled="preview">
        <template #activator="{ props: menuProps }">
          <Tooltip location="bottom" :text="t('size')">
            <template #activator="{ props: tooltipProps }">
              <v-btn
                :aria-label="t('size')"
                density="comfortable"
                :disabled="preview"
                icon="mdi-format-size"
                size="small"
                variant="text"
                v-bind="mergeProps(menuProps, tooltipProps ?? {})"
                @mousedown.prevent
              />
            </template>
          </Tooltip>
        </template>

        <v-list density="compact">
          <v-list-item v-for="(factor, level) in FORMAT_SIZES" :key="level" @click="emit('format', 'size', String(level))">
            <v-list-item-title :style="{ fontSize: `${factor}em` }">{{ level }} – {{ t(`sizes.${level}`) }}</v-list-item-title>
          </v-list-item>
        </v-list>
      </v-menu>

      <Tooltip v-for="button in trailing" :key="button.command" location="bottom" :text="t(button.command)">
        <template #activator="{ props: tooltipProps }">
          <v-btn
            :aria-label="t(button.command)"
            density="comfortable"
            :disabled="preview"
            :icon="button.icon"
            size="small"
            variant="text"
            v-bind="tooltipProps"
            @click="emit('format', button.command)"
            @mousedown.prevent
          />
        </template>
      </Tooltip>

      <Tooltip location="bottom" :text="t('link')">
        <template #activator="{ props: tooltipProps }">
          <v-btn
            :aria-label="t('link')"
            density="comfortable"
            :disabled="preview"
            icon="mdi-link-variant"
            size="small"
            variant="text"
            v-bind="tooltipProps"
            @click="emit('link')"
            @mousedown.prevent
          />
        </template>
      </Tooltip>

      <Tooltip location="bottom" :text="t('slider')">
        <template #activator="{ props: tooltipProps }">
          <v-btn
            :aria-label="t('slider')"
            density="comfortable"
            :disabled="preview"
            icon="mdi-tune-variant"
            size="small"
            variant="text"
            v-bind="tooltipProps"
            @click="emit('slider')"
            @mousedown.prevent
          />
        </template>
      </Tooltip>
    </div>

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
  import { mergeProps } from "vue"
  import { useTheme } from "vuetify/framework"
  import { FORMAT_COLORS, FORMAT_SIZES, type FormatColor, type FormatCommand } from "@/utils/textFormat.ts"

  const props = defineProps<{
    // The preview also moves the checklist's entries
    movable?: boolean
  }>()

  const emit = defineEmits<{
    // A format button or a colour or size from the menus; value is the colour name or the size level
    format: [command: FormatCommand, value?: string]
    // The link button, which opens the link dialog
    link: []
    // The slider button, which opens the slider creator
    slider: []
  }>()

  // The editor shows the formatted note instead of the text fields; the format buttons are off meanwhile
  const preview = defineModel<boolean>("preview", { required: true })

  const leading: { command: FormatCommand, icon: string }[] = [
    { command: "bold", icon: "mdi-format-bold" },
    { command: "italic", icon: "mdi-format-italic" },
    { command: "underline", icon: "mdi-format-underline" }
  ]

  const trailing: { command: FormatCommand, icon: string }[] = [
    { command: "power", icon: "mdi-format-superscript" },
    { command: "subscript", icon: "mdi-format-subscript" },
    { command: "code", icon: "mdi-code-braces" }
  ]

  const colorNames = Object.keys(FORMAT_COLORS) as FormatColor[]

  const { t } = useI18n()
  const theme = useTheme()

  const previewText = computed(() => props.movable ? t("previewMove") : t("preview"))
</script>

<style scoped>
  .note-format-bar {
    min-height: 40px;
  }

  .note-format-bar__formats {
    min-width: 0;
    overflow-x: auto;
    scrollbar-width: none;
  }

  .note-format-bar__formats > * {
    flex: none;
  }
</style>

<i18n lang="json" locale="en">
{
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
  "preview": "Preview",
  "previewMove": "Move entries and preview",
  "edit": "Edit",
  "help": "Formatting help",
  "colors": {
    "red": "Red",
    "orange": "Orange",
    "yellow": "Yellow",
    "green": "Green",
    "teal": "Teal",
    "blue": "Blue",
    "purple": "Purple",
    "pink": "Pink",
    "brown": "Brown",
    "grey": "Grey"
  },
  "sizes": ["Smaller", "Normal", "Large", "Larger", "Largest"]
}
</i18n>

<i18n lang="json" locale="hu">
{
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
  "preview": "Előnézet",
  "previewMove": "Elemek áthelyezése és előnézet",
  "edit": "Szerkesztés",
  "help": "Formázási súgó",
  "colors": {
    "red": "Piros",
    "orange": "Narancs",
    "yellow": "Sárga",
    "green": "Zöld",
    "teal": "Kékeszöld",
    "blue": "Kék",
    "purple": "Lila",
    "pink": "Rózsaszín",
    "brown": "Barna",
    "grey": "Szürke"
  },
  "sizes": ["Kisebb", "Normál", "Nagy", "Nagyobb", "Legnagyobb"]
}
</i18n>
