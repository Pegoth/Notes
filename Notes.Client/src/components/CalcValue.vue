<template>
  <span :class="{ 'calc-value--error': failed }" v-text="text" />
</template>

<script setup lang="ts">
  import { useLocale } from "vuetify/framework"
  import { calculate, type CalcVariables, formatNumber } from "@/utils/calc.ts"

  const props = defineProps<{
    expression: string
    // Shown when the calculation fails; without it a message is
    fallback?: string
    // The note's variables
    values: CalcVariables
  }>()

  const { t } = useI18n()
  const { decimalSeparator } = useLocale()

  const result = computed(() => calculate(props.expression, props.values))
  const failed = computed(() => result.value === undefined && props.fallback === undefined)
  const text = computed(() => result.value === undefined ? props.fallback ?? t("error") : formatNumber(result.value, decimalSeparator.value))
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
