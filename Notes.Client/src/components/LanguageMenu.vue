<template>
  <v-menu location="bottom end">
    <template #activator="{ props }">
      <v-btn :aria-label="t('chooseLanguage')" icon="mdi-earth" v-bind="props" />
    </template>

    <v-list>
      <v-list-item
        v-for="language in languages"
        :key="language.value"
        :active="language.value === appStore.locale"
        :lang="language.value"
        :title="language.text"
        @click="appStore.locale = language.value"
      />
    </v-list>
  </v-menu>
</template>

<script setup lang="ts">
  import { supportedLanguages } from "@/plugins/i18n.ts"
  import { useAppStore } from "@/stores/app.ts"

  const { t } = useI18n()
  const appStore = useAppStore()
  const languages = supportedLanguages.map(l => ({ value: l, text: t("language", 1, { locale: l }) }))
</script>

<i18n lang="json" locale="en">
{
  "chooseLanguage": "Language",
  "language": "English"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "chooseLanguage": "Nyelv",
  "language": "Magyar"
}
</i18n>
