<template>
  <!-- An icon button, sized by its parent like the chevron; the parent's click handler toggles the entry -->
  <v-btn
    :aria-checked="checked"
    :aria-label="t('done')"
    :icon="checked ? 'mdi-checkbox-marked-outline' : 'mdi-checkbox-blank-outline'"
    role="checkbox"
    variant="text"
  />
</template>

<script setup lang="ts">
  defineProps<{
    checked: boolean
  }>()

  const { t } = useI18n()
</script>

<i18n lang="json" locale="en">
{
  "done": "Done"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "done": "Kész"
}
</i18n>
