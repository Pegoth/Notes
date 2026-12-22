<template>
  <!-- The tooltip shows where the link goes, since its text can be anything. The template adds no whitespace: the text around it keeps its own (pre-wrap). -->
  <Tooltip inline location="bottom" :max-width="400" :text="address">
    <template #activator="{ props: tooltipProps }">
      <span v-if="mismatch" class="note-link--error" v-bind="tooltipProps">{{ t("mismatch") }}</span>

      <!-- Always a new tab, which can't reach this one (noopener) or see its address (noreferrer). The parser let only http and https addresses through. -->
      <a
        v-else
        class="note-link"
        draggable="false"
        :href="address"
        rel="noopener noreferrer"
        target="_blank"
        v-bind="tooltipProps"
        @click="onClick"
      ><slot /></a>
    </template>
  </Tooltip>
</template>

<script setup lang="ts">
  import { openNativeLink } from "@/services/native.ts"

  const props = defineProps<{
    // Where it goes, as parseFormatted gave it
    address: string
    // The text named another site, so a message stands in its place
    mismatch?: boolean
  }>()

  const { t } = useI18n()

  // The Android app opens it outside its WebView
  function onClick(event: MouseEvent) {
    if (openNativeLink(props.address)) {
      event.preventDefault()
    }
  }
</script>

<style scoped>
  /* The runs inside have the look */
  .note-link {
    color: inherit;
    -webkit-touch-callout: none;
    text-decoration: none;
  }

  .note-link--error {
    color: rgb(var(--v-theme-error));
    font-style: italic;
  }
</style>

<i18n lang="json" locale="en">
{
  "mismatch": "the link's text names another site"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "mismatch": "a link szövege más oldalt nevez meg"
}
</i18n>
