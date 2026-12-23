<template>
  <div v-if="isShown">
    <v-alert
      v-if="isMissing"
      class="mb-3"
      density="compact"
      :text="t('missing')"
      type="info"
      variant="tonal"
    />

    <v-btn
      block
      color="primary"
      :href="getAppLinkAddress(token)"
      prepend-icon="mdi-cellphone"
      :text="t('open')"
      variant="tonal"
    />
  </div>
</template>

<script setup lang="ts">
  import { isNativeApp } from "@/services/native.ts"
  import { getAppLinkAddress } from "@/utils/shareLink.ts"

  // Hands a sharing link over to the Android app: only in a browser on Android, where the app can be
  defineProps<{ token: string }>()

  const { t } = useI18n()
  const route = useRoute()

  const isShown = !isNativeApp && /\bAndroid\b/.test(navigator.userAgent)

  // The browser came back here, because nothing took the link
  const isMissing = computed(() => route.query.app === "missing")
</script>

<i18n lang="json" locale="en">
{
  "open": "Open in the Notes app",
  "missing": "The Notes app didn't open. It isn't on this phone, or it is older than version 1.8.0. You can go on here in the browser."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "open": "Megnyitás a Jegyzetek alkalmazásban",
  "missing": "A Jegyzetek alkalmazás nem nyílt meg. Nincs ezen a telefonon, vagy régebbi az 1.8.0 verziónál. Itt, a böngészőben is folytathatja."
}
</i18n>
