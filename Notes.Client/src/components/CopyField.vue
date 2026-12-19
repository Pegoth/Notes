<template>
  <v-text-field
    class="copy-field"
    density="comfortable"
    hide-details
    :label="label"
    :model-value="value"
    readonly
    variant="outlined"
    @focus="($event.target as HTMLInputElement).select()"
  >
    <!-- Not append-inner-icon, whose button can't be named -->
    <template #append-inner>
      <Tooltip location="bottom" :text="copied ? t('copied') : t('copy')">
        <template #activator="{ props: tooltipProps }">
          <v-btn
            :aria-label="t('copyOf', { label })"
            density="comfortable"
            :icon="copied ? 'mdi-check' : 'mdi-content-copy'"
            size="small"
            variant="text"
            v-bind="tooltipProps"
            @click="copy(value)"
          />
        </template>
      </Tooltip>
    </template>
  </v-text-field>
</template>

<script setup lang="ts">
  import { useClipboard } from "@vueuse/core"

  defineProps<{
    label: string
    value: string
  }>()

  const { t } = useI18n()
  // legacy: execCommand where the Clipboard API is missing (plain http on a LAN address) or refused
  const { copy, copied } = useClipboard({ legacy: true })
</script>

<style scoped>
  .copy-field :deep(input) {
    font-family: ui-monospace, "Cascadia Mono", "Roboto Mono", Consolas, monospace;
    font-size: 0.875rem;
    text-overflow: ellipsis;
  }
</style>

<i18n lang="json" locale="en">
{
  "copy": "Copy",
  "copyOf": "Copy: {label}",
  "copied": "Copied"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "copy": "Másolás",
  "copyOf": "Másolás: {label}",
  "copied": "Másolva"
}
</i18n>
