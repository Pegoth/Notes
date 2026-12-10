<template>
  <div class="checklist-preview">
    <div
      v-for="{ item, depth } in entries"
      :key="item.id"
      class="checklist-preview__entry d-flex align-start"
      :class="{ 'text-medium-emphasis': item.checked }"
      :style="{ paddingInlineStart: `${depth * 20}px` }"
    >
      <!-- P7 makes the checkbox and the chevron interactive -->
      <v-icon
        class="checklist-preview__icon me-1"
        :icon="item.checked ? 'mdi-checkbox-marked-outline' : 'mdi-checkbox-blank-outline'"
        size="small"
      />

      <span class="checklist-preview__text" :class="{ 'text-decoration-line-through': item.checked }">{{ item.text }}</span>

      <v-icon
        v-if="item.children.length > 0 && item.collapsed"
        class="checklist-preview__icon ms-1"
        icon="mdi-chevron-right"
        size="small"
      />
    </div>
  </div>
</template>

<script setup lang="ts">
  import type { ChecklistItemData } from "@/models/api.ts"
  import { flattenVisible } from "@/utils/checklistTree.ts"

  const props = withDefaults(defineProps<{
    items: ChecklistItemData[]
    // At most this many entries are shown
    limit?: number
  }>(), {
    limit: Infinity
  })

  const entries = computed(() => flattenVisible(props.items, props.limit))
</script>

<style scoped>
  .checklist-preview__entry {
    line-height: 1.5;
  }

  .checklist-preview__icon {
    margin-top: 2px;
  }

  .checklist-preview__text {
    min-width: 0;
    overflow-wrap: anywhere;
    white-space: pre-wrap;
  }
</style>
