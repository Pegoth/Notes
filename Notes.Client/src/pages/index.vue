<template>
  <PageTitle :title="t('pages./')" />

  <div class="page pa-4">
    <v-empty-state icon="mdi-note-multiple-outline" :text="t('empty')" />
  </div>
</template>

<script setup lang="ts">
  const { t } = useI18n()
</script>

<i18n lang="json" locale="en">
{
  "empty": "No notes yet."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "empty": "Még nincsenek jegyzetek."
}
</i18n>
