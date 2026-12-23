<template>
  <!-- An icon button, sized by its parent like the chevron; the parent's click handler toggles the entry -->
  <v-btn
    :aria-checked="checked"
    :aria-label="t('done')"
    :aria-readonly="readonly || undefined"
    :class="{ 'checklist-checkbox--readonly': readonly }"
    :icon="checked ? 'mdi-checkbox-marked-outline' : 'mdi-checkbox-blank-outline'"
    :ripple="!readonly"
    role="checkbox"
    :tabindex="readonly ? -1 : undefined"
    variant="text"
  />
</template>

<script setup lang="ts">
  defineProps<{
    checked: boolean
    // Shows the state only
    readonly?: boolean
  }>()

  const { t } = useI18n()
</script>

<style scoped>
  .checklist-checkbox--readonly {
    pointer-events: none;
  }
</style>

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
