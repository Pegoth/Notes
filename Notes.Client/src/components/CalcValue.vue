<template>
  <span :class="{ 'calc-value--error': failed }" v-text="text" />
</template>

<script setup lang="ts">
  import { useLocale } from "vuetify/framework"
  import { formatResult } from "@/utils/calc.ts"

  const props = defineProps<{
    // With the number format, if it has one
    expression: string
    // Undefined when the calculation fails
    result?: number
    // Shown then; without it a message is
    fallback?: string
  }>()

  const { t } = useI18n()
  const { decimalSeparator, numericGroupSeparator } = useLocale()

  const failed = computed(() => props.result === undefined && props.fallback === undefined)
  const text = computed(() => props.result === undefined
    ? props.fallback ?? t("error")
    : formatResult(props.result, props.expression, { decimal: decimalSeparator.value, group: numericGroupSeparator.value }))
</script>

<style scoped>
  .calc-value--error {
    color: rgb(var(--v-theme-error));
    font-style: italic;
  }
</style>

<i18n lang="json" locale="en">
{
  "error": "calculation error"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "error": "számítási hiba"
}
</i18n>
