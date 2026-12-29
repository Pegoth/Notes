<template>
  <span class="formatted-text note-text"><FormattedRuns :runs="runs" /></span>
</template>

<script setup lang="ts">
  import { useSliders } from "@/composables/useSliders.ts"
  import { provideTickBoxes } from "@/composables/useTickBoxes.ts"
  import { findFormatPairs, type FormatRun, parseFormatted } from "@/utils/textFormat.ts"

  const props = defineProps<{
    // Text with format tags
    text: string
    // A click on a tick box can change the text; otherwise the boxes only show their state
    tickable?: boolean
  }>()

  const emit = defineEmits<{
    // A tick box was clicked: where its "[" is in the text
    tick: [place: number]
  }>()

  const runs = computed(() => parseFormatted(props.text))

  // Outside a note, the text's own sliders
  useSliders(() => props.text)
  provideTickBoxes({
    tickable: computed(() => props.tickable),
    tick: (place, slider) => emit("tick", slider ? labelStart(slider) + place : place)
  })

  // Where a slider's label is in the text: a label is a text of its own, with places counted from its start
  function labelStart(slider: FormatRun): number {
    const index = runs.value.filter(run => run.slider).indexOf(slider)
    return findFormatPairs(props.text).filter(pair => pair.slider)[index]?.open.end ?? 0
  }
</script>
