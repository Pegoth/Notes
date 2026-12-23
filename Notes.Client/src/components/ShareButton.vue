<template>
  <Tooltip location="bottom" :text="t('share')">
    <template #activator="{ props: tooltipProps }">
      <v-btn
        :aria-label="t('share')"
        :color="sharing ? 'primary' : undefined"
        :icon="sharing ? 'mdi-share-variant' : 'mdi-share-variant-outline'"
        v-bind="mergeProps($attrs, tooltipProps ?? {})"
        @click="visible = true"
      />
    </template>
  </Tooltip>

  <ShareDialog v-model="visible" :note-id="noteId" />
</template>

<script setup lang="ts">
  import type { NoteSharing } from "@/models/api.ts"
  import { mergeProps } from "vue"

  defineOptions({ inheritAttrs: false })

  defineProps<{
    noteId: string
    // Coloured while the note is shared
    sharing: NoteSharing | null
  }>()

  const { t } = useI18n()
  const visible = ref(false)
</script>

<i18n lang="json" locale="en">
{
  "share": "Share"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "share": "Megosztás"
}
</i18n>
