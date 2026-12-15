<template>
  <!-- As wide as the text, like a separator: FormattedText keeps the line breaks around it, so it takes lines of its own -->
  <span class="code-block format-code">
    <span v-if="ranges?.length" class="code-block__lines"><HighlightedText :ranges="ranges" :text="text" /></span>
    <span v-else class="code-block__lines" v-text="text" />

    <Tooltip location="bottom" :text="copied ? t('copied') : t('copy')">
      <template #activator="{ props: tooltipProps }">
        <!-- stop: a click on a checklist entry's text ticks it -->
        <v-btn
          :aria-label="t('copy')"
          class="code-block__copy"
          density="compact"
          :icon="copied ? 'mdi-check' : 'mdi-content-copy'"
          size="small"
          variant="text"
          v-bind="tooltipProps"
          @click.stop="copy(text)"
        />
      </template>
    </Tooltip>
  </span>
</template>

<script setup lang="ts">
  import type { TextRange } from "@/utils/noteSearch.ts"

  import { useClipboard } from "@vueuse/core"

  defineProps<{
    // The block's lines, as typed
    text: string
    // The filter's matches in them
    ranges?: readonly TextRange[]
  }>()

  const { t } = useI18n()
  // legacy: execCommand where the Clipboard API is missing (plain http on a LAN address) or refused
  const { copy, copied } = useClipboard({ legacy: true })
</script>

<style scoped>
  .code-block {
    border: thin solid rgba(var(--v-border-color), var(--v-border-opacity));
    border-radius: 4px;
    box-sizing: border-box;
    display: inline-block;
    padding: 6px 36px 6px 10px;
    position: relative;
    vertical-align: top;
    width: 100%;
  }

  /* Wrapped like the note's text; the editor's preview scrolls it sideways instead */
  .code-block__lines {
    display: block;
    font-family: ui-monospace, "Cascadia Mono", "Roboto Mono", Consolas, monospace;
    font-size: 0.875em;
    line-height: 1.5;
    overflow-wrap: anywhere;
    white-space: pre-wrap;
  }

  .code-block__copy {
    position: absolute;
    right: 2px;
    top: 2px;
  }
</style>

<i18n lang="json" locale="en">
{
  "copy": "Copy",
  "copied": "Copied"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "copy": "Másolás",
  "copied": "Másolva"
}
</i18n>
