<template>
  <!-- One span per run, set with v-text so the template adds no whitespace: the parent keeps the text's own line breaks (pre-wrap) -->
  <span class="formatted-text">
    <template v-for="{ run, index: i, link } in parts" :key="i">
      <!-- A link's runs are one link -->
      <NoteLink v-if="link" :address="run.link!" :mismatch="run.mismatch">
        <span v-for="piece in link" :key="piece.index" :class="classOf(piece.run)" :style="styleOf(piece.run)"><HighlightedText v-if="matches?.[piece.index]?.length" :ranges="matches[piece.index]!" :text="piece.run.text" /><template v-else>{{ piece.run.text }}</template></span>
      </NoteLink>

      <span v-else-if="run.separator" class="formatted-text__separator format-separator" role="separator" />

      <!-- A later slider of the same name shows the first one's -->
      <NoteSlider
        v-else-if="run.slider"
        :label="run.text"
        :slider="sliders.get(run.slider.name) ?? run.slider"
        :value="values.get(run.slider.name) ?? run.slider.value"
        @update="setValue(run, $event)"
      />

      <CalcValue
        v-else-if="run.calc !== undefined"
        :class="classOf(run)"
        :expression="run.calc"
        :fallback="run.fallback"
        :style="styleOf(run)"
        :values="values"
      />

      <CodeBlock
        v-else-if="run.code === 'block'"
        :class="classOf(run)"
        :ranges="matches?.[i]"
        :style="styleOf(run)"
        :text="run.text"
      />

      <span v-else-if="matches?.[i]?.length" :class="classOf(run)" :style="styleOf(run)"><HighlightedText :ranges="matches[i]" :text="run.text" /></span>

      <span
        v-else
        :class="classOf(run)"
        :style="styleOf(run)"
        v-text="run.text"
      />
    </template>
  </span>
</template>

<script setup lang="ts">
  import type { StyleValue } from "vue"
  import { useTheme } from "vuetify/framework"
  import { useHighlight } from "@/composables/useHighlight.ts"
  import { useSliders } from "@/composables/useSliders.ts"
  import { findMatches, rangesWithin, type TextRange } from "@/utils/noteSearch.ts"
  import { FORMAT_COLORS, FORMAT_SIZES, type FormatRun, parseFormatted, SCRIPT_SIZE } from "@/utils/textFormat.ts"

  const props = defineProps<{
    // Text with format tags
    text: string
  }>()

  // How far a superscript is raised and a subscript lowered, as a share of the text size around it
  const POWER_SHIFT = 0.4
  const SUBSCRIPT_SHIFT = 0.2

  // Monospaced text looks larger than the note's font at the same size
  const CODE_SIZE = 0.875

  const theme = useTheme()
  const runs = computed(() => parseFormatted(props.text))

  interface Part {
    run: FormatRun
    // The run's place in `runs`
    index: number
    // The runs of a link, which follow each other
    link?: { run: FormatRun, index: number }[]
  }

  // The runs, with those of one link together
  const parts = computed(() => {
    const result: Part[] = []
    for (const [index, run] of runs.value.entries()) {
      const last = result.at(-1)
      if (run.link !== undefined && last?.link && last.run.link === run.link && !run.mismatch && !last.run.mismatch) {
        last.link.push({ run, index })
      } else {
        result.push({ run, index, link: run.link === undefined ? undefined : [{ run, index }] })
      }
    }

    return result
  })

  const terms = useHighlight()
  // The note's sliders and variables, which the calculations use wherever they are in the note
  const { sliders, values, set } = useSliders(() => props.text)

  // The filter's matches in each run, found in the text the runs show together, so a match can go on from one run into the next; undefined when there are none
  const matches = computed<TextRange[][] | undefined>(() => {
    if (terms.value.length === 0) {
      return undefined
    }

    // A slider is a line of its own, and its label marks its own matches
    const shown = runs.value.map(run => run.separator || run.slider ? "" : run.text)
    const ranges = findMatches(shown.join(""), terms.value)
    if (ranges.length === 0) {
      return undefined
    }

    let start = 0
    return shown.map(text => {
      start += text.length
      return rangesWithin(ranges, start - text.length, start)
    })
  })

  function setValue(run: FormatRun, value: number) {
    if (run.slider) {
      set(run.slider.name, value)
    }
  }

  function classOf(run: FormatRun) {
    return {
      "formatted-text__bold": run.bold,
      "formatted-text__italic": run.italic,
      "formatted-text__underline": run.underline || run.link,
      "formatted-text__colored": run.color || run.link,
      "formatted-text__script": run.scripts && run.code !== "block",
      "formatted-text__code format-code": run.code === "inline"
    }
  }

  // A code block sizes its own lines and isn't raised or lowered
  function styleOf(run: FormatRun): StyleValue | undefined {
    // A link is blue unless it has a colour of its own
    const color = run.color ?? (run.link === undefined ? undefined : "blue")
    if (!color && run.size === undefined && !run.scripts && run.code !== "inline") {
      return undefined
    }

    // Each run is a child of the root, so its font size is relative to the root's; its offset is relative to its own size
    let size = FORMAT_SIZES[run.size ?? 1]!
    let shift = 0
    for (const script of run.scripts ?? []) {
      shift += (script === "power" ? -POWER_SHIFT : SUBSCRIPT_SHIFT) * size
      size *= SCRIPT_SIZE
    }

    if (run.code === "block") {
      shift = 0
    } else if (run.code === "inline") {
      size *= CODE_SIZE
    }

    return {
      color: color && FORMAT_COLORS[color][theme.current.value.dark ? "dark" : "light"],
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

  /* The box goes on with the text over a line break */
  .formatted-text__code {
    border-radius: 3px;
    box-decoration-break: clone;
    font-family: ui-monospace, "Cascadia Mono", "Roboto Mono", Consolas, monospace;
    padding: 0.1em 0.3em;
  }

  /* As wide as the text, in the middle of a line of its own: the line breaks around it stay in the text, so it takes one line, as its hyphens do in the editor */
  .formatted-text__separator {
    display: inline-block;
    vertical-align: middle;
    width: 100%;
  }
</style>
