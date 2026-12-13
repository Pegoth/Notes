<template>
  <!-- Kept in the app store, so in this browser's local storage like the theme -->
  <v-card id="device" prepend-icon="mdi-monitor-cellphone" :subtitle="t('subtitle')" :title="t('title')">
    <v-card-text>
      <v-switch
        v-model="appStore.openWithEditOnly"
        color="primary"
        :hint="t('openWithEditOnlyHint')"
        :label="t('openWithEditOnly')"
        persistent-hint
      />
    </v-card-text>
  </v-card>
</template>

<script setup lang="ts">
  import { useAppStore } from "@/stores/app.ts"

  const { t } = useI18n()
  const appStore = useAppStore()
</script>

<i18n lang="json" locale="en">
{
  "title": "This device",
  "subtitle": "Not shared with your other devices",
  "openWithEditOnly": "Open notes only with the Edit button",
  "openWithEditOnlyHint": "When off, a click on a note opens it too, except on its checkboxes, the text of its checklist entries and its other buttons"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Ez az eszköz",
  "subtitle": "Nem kerül át a többi eszközre",
  "openWithEditOnly": "Jegyzetek megnyitása csak a Szerkesztés gombbal",
  "openWithEditOnlyHint": "Kikapcsolva a jegyzetre kattintás is megnyitja, kivéve a jelölőnégyzeteken, a teendőlista elemeinek szövegén és a többi gombon"
}
</i18n>
