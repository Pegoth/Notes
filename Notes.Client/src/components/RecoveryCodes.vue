<template>
  <div class="d-flex flex-column ga-4">
    <v-alert density="compact" :text="t('once')" type="warning" variant="tonal" />

    <ul class="recovery-codes">
      <li v-for="code in codes" :key="code">{{ code }}</li>
    </ul>

    <div>
      <v-btn
        :prepend-icon="copied ? 'mdi-check' : 'mdi-content-copy'"
        :text="copied ? t('copied') : t('copy')"
        variant="tonal"
        @click="copy(codes.join('\n'))"
      />
    </div>
  </div>
</template>

<script setup lang="ts">
  import { useClipboard } from "@vueuse/core"

  defineProps<{
    // The new codes, which the server can't show again
    codes: string[]
  }>()

  const { t } = useI18n()
  // legacy: execCommand where the Clipboard API is missing (plain http on a LAN address) or refused
  const { copy, copied } = useClipboard({ legacy: true })
</script>

<style scoped>
  .recovery-codes {
    display: grid;
    font-family: ui-monospace, "Cascadia Mono", "Roboto Mono", Consolas, monospace;
    gap: 4px 24px;
    grid-template-columns: repeat(auto-fit, minmax(180px, 1fr));
    list-style: none;
    padding: 0;
  }
</style>

<i18n lang="json" locale="en">
{
  "once": "Save these recovery codes now, for example in a password manager: they are shown only this once. If you lose your authenticator app, each of them lets you log in once.",
  "copy": "Copy all",
  "copied": "Copied"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "once": "Mentse el most ezeket a helyreállítási kódokat, például egy jelszókezelőbe: csak most az egyszer láthatók. Ha elveszíti a hitelesítő alkalmazását, mindegyikkel egyszer be tud jelentkezni.",
  "copy": "Összes másolása",
  "copied": "Másolva"
}
</i18n>
