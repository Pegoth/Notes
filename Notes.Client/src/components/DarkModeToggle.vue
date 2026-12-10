<template>
  <Tooltip location="left" :text="t('toggleDarkMode')">
    <template #activator="{ props }">
      <v-btn :aria-label="t('toggleDarkMode')" v-bind="props" icon="mdi-theme-light-dark" @click="toggleDarkMode" />
    </template>
  </Tooltip>
</template>

<script setup lang="ts">
  import { useTheme } from "vuetify/framework"
  import { useAppStore } from "@/stores/app.ts"

  const { t } = useI18n()
  const appStore = useAppStore()
  const theme = useTheme()

  function toggleDarkMode() {
    appStore.isDarkMode = !appStore.isDarkMode
    theme.change(appStore.theme)
  }
</script>

<i18n lang="json" locale="en">
{
  "toggleDarkMode": "Toggle Dark/Light Mode"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "toggleDarkMode": "Sötét/Világos mód váltása"
}
</i18n>
