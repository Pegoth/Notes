<template>
  <!-- Stays until the reload: edits are already in IndexedDB, so reloading loses nothing -->
  <v-snackbar :model-value="needRefresh" multi-line :timeout="-1">
    {{ t("newVersion") }}

    <template #actions>
      <v-btn :loading="reloading" :text="t('reload')" variant="text" @click="reload" />
    </template>
  </v-snackbar>
</template>

<script setup lang="ts">
  import { applyUpdate, needRefresh } from "@/services/pwa.ts"

  const { t } = useI18n()
  const reloading = ref(false)

  // The page reloads once the new version takes control
  async function reload() {
    reloading.value = true
    await applyUpdate()
  }
</script>

<i18n lang="json" locale="en">
{
  "newVersion": "A new version of Notes is available.",
  "reload": "Reload"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "newVersion": "Elérhető a Notes új verziója.",
  "reload": "Újratöltés"
}
</i18n>
