<template>
  <!-- Like the bar's buttons, the list doesn't take the focus from the text -->
  <v-list density="compact" @mousedown.prevent>
    <template v-if="command === 'color'">
      <v-list-item v-for="name in colorNames" :key="name" :title="t(`colors.${name}`)" @click="emit('select', name)">
        <template #prepend>
          <v-icon :color="FORMAT_COLORS[name][theme.current.value.dark ? 'dark' : 'light']" icon="mdi-circle" />
        </template>
      </v-list-item>
    </template>

    <template v-else>
      <v-list-item v-for="(factor, level) in FORMAT_SIZES" :key="level" @click="emit('select', String(level))">
        <v-list-item-title :style="{ fontSize: `${factor}em` }">{{ level }} – {{ t(`sizes.${level}`) }}</v-list-item-title>
      </v-list-item>
    </template>
  </v-list>
</template>

<script setup lang="ts">
  import { useTheme } from "vuetify/framework"
  import { FORMAT_COLORS, FORMAT_SIZES, type FormatColor } from "@/utils/textFormat.ts"

  defineProps<{
    // The format whose values are listed
    command: "color" | "size"
  }>()

  const emit = defineEmits<{
    // The colour name or the size level
    select: [value: string]
  }>()

  const { t } = useI18n()
  const theme = useTheme()

  const colorNames = Object.keys(FORMAT_COLORS) as FormatColor[]
</script>

<i18n lang="json" locale="en">
{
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
