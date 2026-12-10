<template>
  <v-btn
    :aria-expanded="!collapsed"
    :aria-label="collapsed ? t('expand') : t('collapse')"
    :icon="collapsed ? 'mdi-chevron-right' : 'mdi-chevron-down'"
    variant="text"
  />
</template>

<script setup lang="ts">
  defineProps<{
    collapsed: boolean
  }>()

  const { t } = useI18n()
</script>

<i18n lang="json" locale="en">
{
  "expand": "Expand",
  "collapse": "Collapse"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "expand": "Kibontás",
  "collapse": "Összecsukás"
}
</i18n>
