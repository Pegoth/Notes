<template>
  <!-- One span per run, set with v-text so the template adds no whitespace: the parent keeps the text's own line breaks (pre-wrap) -->
  <span class="formatted-text">
    <template v-for="(run, i) in runs" :key="i">
      <span v-if="run.separator" class="formatted-text__separator format-separator" role="separator" />

      <span
        v-else
        :class="{
          'formatted-text__bold': run.bold,
          'formatted-text__italic': run.italic,
          'formatted-text__underline': run.underline,
          'formatted-text__colored': run.color,
          'formatted-text__script': run.scripts
        }"
        :style="styleOf(run)"
        v-text="run.text"
      />
    </template>
  </span>
</template>

<script setup lang="ts">
  import type { StyleValue } from "vue"
  import { useTheme } from "vuetify/framework"
  import { FORMAT_COLORS, FORMAT_SIZES, type FormatRun, parseFormatted, SCRIPT_SIZE } from "@/utils/textFormat.ts"

  const props = defineProps<{
    // Text with format tags (plan §3.11)
    text: string
  }>()

  // How far a superscript is raised and a subscript lowered, as a share of the text size around it
  const POWER_SHIFT = 0.4
  const SUBSCRIPT_SHIFT = 0.2

  const theme = useTheme()
  const runs = computed(() => parseFormatted(props.text))

  function styleOf(run: FormatRun): StyleValue | undefined {
    if (!run.color && run.size === undefined && !run.scripts) {
      return undefined
    }

    // Each run is a child of the root, so its font size is relative to the root's; its offset is relative to its own size
    let size = FORMAT_SIZES[run.size ?? 1]!
    let shift = 0
    for (const script of run.scripts ?? []) {
      shift += (script === "power" ? -POWER_SHIFT : SUBSCRIPT_SHIFT) * size
      size *= SCRIPT_SIZE
    }

    return {
      color: run.color && FORMAT_COLORS[run.color][theme.current.value.dark ? "dark" : "light"],
      fontSize: size === 1 ? undefined : `${size}em`,
      top: shift === 0 ? undefined : `${shift / size}em`
    }
  }
</script>

<style scoped>
  .formatted-text__bold {
    font-weight: 700;
  }

  .formatted-text__italic {
    font-style: italic;
  }

  /* Only the line: a struck-through checklist entry keeps its strike over the underline */
  .formatted-text__underline {
    text-decoration-line: underline;
  }

  .formatted-text__script {
    position: relative;
  }

  /* As wide as the text, in the middle of a line of its own: the line breaks around it stay in the text, so it takes one line, as its hyphens do in the editor */
  .formatted-text__separator {
    display: inline-block;
    vertical-align: middle;
    width: 100%;
  }
</style>
