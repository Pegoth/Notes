<template>
  <!-- On one line, so the template adds no whitespace: the parent keeps the text's own (pre-wrap) -->
  <span><template v-for="(piece, i) in pieces" :key="i"><mark v-if="piece.match" class="search-match" v-text="piece.text" /><template v-else>{{ piece.text }}</template></template></span>
</template>

<script setup lang="ts">
  import { useHighlight } from "@/composables/useHighlight.ts"
  import { findMatches, splitByRanges, type TextRange } from "@/utils/noteSearch.ts"

  const props = defineProps<{
    text: string
    // The matches in the text; found from the filter's terms when absent
    ranges?: readonly TextRange[]
  }>()

  const terms = useHighlight()
  const pieces = computed(() => splitByRanges(props.text, props.ranges ?? findMatches(props.text, terms.value)))
</script>
