<template>
  <!-- A line of its own, as wide as the text, like a separator. Clicks stay here: on a card they would open the note, on a checklist entry tick it. -->
  <span ref="root" class="note-slider" @click.stop @pointerdown="onPointerDown">
    <!-- The label may hold formats and calculations; FormattedText marks the filter's matches in it too. Only hyphens would be a separator line there, so they stay text. -->
    <span v-if="label" class="note-slider__label"><template v-if="isSeparatorLine(label)">{{ label }}</template><FormattedText v-else :text="label" :tickable="tickBoxes?.tickable.value" @tick="emit('tick', $event)" /></span>

    <span class="note-slider__controls">
      <v-btn
        :aria-label="t('decrease')"
        density="comfortable"
        :disabled="value <= slider.min"
        icon="mdi-minus"
        size="small"
        variant="text"
        @click="emit('update', stepSlider(slider, value, -1))"
      />

      <v-slider
        :aria-label="name"
        class="note-slider__track"
        color="primary"
        density="compact"
        hide-details
        :max="slider.max"
        :min="slider.min"
        :model-value="value"
        :step="slider.step"
        @update:model-value="emit('update', $event)"
      />

      <v-btn
        :aria-label="t('increase')"
        density="comfortable"
        :disabled="value >= slider.max"
        icon="mdi-plus"
        size="small"
        variant="text"
        @click="emit('update', stepSlider(slider, value, 1))"
      />

      <!-- Takes the device's decimal separator; a value out of range is taken back into it when the field loses the focus -->
      <v-number-input
        :aria-label="name"
        class="note-slider__input"
        control-variant="hidden"
        density="compact"
        hide-details
        :max="slider.max"
        :min="slider.min"
        :model-value="value"
        :precision="sliderDecimals(slider)"
        :step="slider.step"
        variant="outlined"
        @update:model-value="onInput"
      />

      <Tooltip location="bottom" :text="resetText">
        <template #activator="{ props: tooltipProps }">
          <v-btn
            :aria-label="resetText"
            density="comfortable"
            :disabled="value === slider.value"
            icon="mdi-restore"
            size="small"
            variant="text"
            v-bind="tooltipProps"
            @click="emit('update', slider.value)"
          />
        </template>
      </Tooltip>
    </span>
  </span>
</template>

<script setup lang="ts">
  import { useLocale } from "vuetify/framework"
  import { useTickBoxes } from "@/composables/useTickBoxes.ts"
  import { formatNumber } from "@/utils/calc.ts"
  import { sliderDecimals, stepSlider } from "@/utils/slider.ts"
  import { isSeparatorLine, parseFormatted, type SliderDefinition } from "@/utils/textFormat.ts"

  const props = defineProps<{
    slider: SliderDefinition
    // The variable's value
    value: number
    // The text between the slider's tags, with its format tags
    label: string
  }>()

  const emit = defineEmits<{
    update: [value: number]
    // A tick box in the label was clicked: where it is in the label
    tick: [place: number]
  }>()

  const { t } = useI18n()
  const { decimalSeparator } = useLocale()
  const tickBoxes = useTickBoxes()

  const resetText = computed(() => t("reset", { value: formatNumber(props.slider.value, decimalSeparator.value, sliderDecimals(props.slider)) }))

  // What the controls are called: the label's text without its tags (and its calculations), else the variable's name
  const name = computed(() => parseFormatted(props.label).map(run => run.text).join("").trim() || props.slider.name)

  const root = useTemplateRef("root")

  // A drag that starts here and ends outside the slider clicks the element around both: on a card that would open the note, on a checklist entry tick it
  function onPointerDown() {
    function onClick(event: MouseEvent) {
      if (!root.value?.contains(event.target as Node)) {
        event.stopPropagation()
      }
    }

    function onEnd() {
      globalThis.removeEventListener("pointerup", onEnd, true)
      globalThis.removeEventListener("pointercancel", onEnd, true)
      // The click comes right after the pointerup
      setTimeout(() => globalThis.removeEventListener("click", onClick, true))
    }

    globalThis.addEventListener("click", onClick, true)
    globalThis.addEventListener("pointerup", onEnd, true)
    globalThis.addEventListener("pointercancel", onEnd, true)
  }

  // An emptied field changes nothing
  function onInput(value: number | null) {
    if (value !== null) {
      emit("update", value)
    }
  }
</script>

<style scoped>
  /* Its own line, as a separator takes one: the line breaks around it stay in the text */
  .note-slider {
    display: inline-block;
    vertical-align: middle;
    white-space: normal;
    width: 100%;
  }

  .note-slider__label {
    display: block;
    overflow-wrap: anywhere;
  }

  .note-slider__controls {
    align-items: center;
    display: flex;
  }

  .note-slider__track {
    flex: 1 1 0;
    min-width: 48px;
  }

  /* Vuetify keeps 8px beside the track for the thumb; the buttons' own padding leaves it room enough */
  .note-slider__track :deep(.v-input__control) {
    margin-inline: 4px;
  }

  .note-slider__input {
    flex: 0 0 76px;
    margin-inline-start: 4px;
  }
</style>

<i18n lang="json" locale="en">
{
  "decrease": "Decrease",
  "increase": "Increase",
  "reset": "Reset to {value}"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "decrease": "Csökkentés",
  "increase": "Növelés",
  "reset": "Visszaállítás erre: {value}"
}
</i18n>
