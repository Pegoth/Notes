<template>
  <!-- The scrim takes the click that closes the menu (see NotificationBell) -->
  <v-menu location="bottom end" scrim="transparent">
    <template #activator="{ props }">
      <v-btn :aria-label="t('chooseLanguage', { language: t('language') })" icon v-bind="props">
        <v-badge
          class="language-menu__badge"
          color="white"
          :content="appStore.locale.toUpperCase()"
          location="bottom end"
        >
          <v-icon icon="mdi-earth" />
        </v-badge>
      </v-btn>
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

<style scoped>
  .language-menu__badge :deep(.v-badge__badge) {
    /* A gap in the colour behind it, which is the top bar's unless the page sets another: the globe can be white too */
    box-shadow: 0 0 0 2px var(--language-menu-behind, rgb(var(--v-theme-primary)));
    /* The dark theme's blue is too light on white */
    color: #0d47a1;
    font-size: 0.6875rem;
    font-weight: 700;
    height: 14px;
    min-width: 0;
    padding: 0 4px;
  }
</style>

<i18n lang="json" locale="en">
{
  "chooseLanguage": "Language: {language}",
  "language": "English"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "chooseLanguage": "Nyelv: {language}",
  "language": "Magyar"
}
</i18n>
