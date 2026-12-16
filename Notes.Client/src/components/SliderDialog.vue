<template>
  <v-dialog v-model="visible" max-width="100%" width="500px">
    <v-card prepend-icon="mdi-tune-variant" :title="t('title')">
      <template #append>
        <Tooltip location="bottom" :text="t('close')">
          <template #activator="{ props: tooltipProps }">
            <v-btn
              :aria-label="t('close')"
              density="comfortable"
              icon="mdi-close"
              variant="text"
              v-bind="tooltipProps"
              @click="visible = false"
            />
          </template>
        </Tooltip>
      </template>

      <v-form :key="formKey" @submit.prevent="insert">
        <v-card-text>
          <v-text-field
            v-model="label"
            autofocus
            :error-messages="labelError"
            :hint="t('labelHint')"
            :label="t('label')"
          />

          <v-text-field
            v-model="name"
            class="mt-2"
            :error-messages="nameError"
            :hint="nameHint"
            :label="t('name')"
            persistent-hint
          />

          <!-- The tag's order: minimum, default, maximum, step. The fields take the device's decimal separator. -->
          <v-row class="mt-2" dense>
            <v-col cols="6">
              <v-number-input v-model="min" :error-messages="minError" :label="t('min')" :precision="null" />
            </v-col>

            <v-col cols="6">
              <v-number-input v-model="initial" :error-messages="initialError" :label="t('default')" :precision="null" />
            </v-col>

            <v-col cols="6">
              <v-number-input v-model="max" :error-messages="maxError" :label="t('max')" :precision="null" />
            </v-col>

            <v-col cols="6">
              <v-number-input v-model="step" :error-messages="stepError" :label="t('step')" :precision="null" />
            </v-col>
          </v-row>

          <div class="text-subtitle-2 mt-2">{{ t("preview") }}</div>

          <template v-if="valid">
            <code class="slider-dialog__tag d-block my-2">{{ tag }}</code>
            <FormattedText :text="tag" />
          </template>

          <div v-else class="text-medium-emphasis text-body-2 font-italic mt-2">{{ t("invalid") }}</div>
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <v-spacer />
          <v-btn :text="t('cancel')" variant="plain" @click="visible = false" />

          <v-btn
            color="primary"
            :disabled="!valid"
            :text="t('insert')"
            type="submit"
            variant="tonal"
          />
        </v-card-actions>
      </v-form>
    </v-card>
  </v-dialog>
</template>

<script setup lang="ts">
  import { provideSliders } from "@/composables/useSliders.ts"
  import { freeSliderName, sliderTag } from "@/utils/slider.ts"
  import { isSliderName, isSliderOnly, MAX_SLIDER_NUMBER } from "@/utils/textFormat.ts"

  const visible = defineModel<boolean>({ required: true })

  const props = defineProps<{
    // The label it starts with: the text that was selected
    initialLabel: string
    // The names the note's sliders have, in lower case
    usedNames: ReadonlySet<string>
  }>()

  const emit = defineEmits<{
    // The new slider's tag
    insert: [tag: string]
  }>()

  const { t } = useI18n()
  const formKey = ref(0)
  const label = ref("")
  const name = ref("")
  const min = ref<number | null>(1)
  const initial = ref<number | null>(1)
  const max = ref<number | null>(10)
  const step = ref<number | null>(1)

  // Start afresh every time, with a name the note doesn't use yet
  watch(visible, isVisible => {
    if (isVisible) {
      label.value = props.initialLabel
      name.value = freeSliderName(props.usedNames)
      min.value = 1
      initial.value = 1
      max.value = 10
      step.value = 1
      formKey.value++
    }
  })

  const trimmedName = computed(() => name.value.trim())

  // The closing tag would end the label early
  const labelError = computed(() => /\$\{\/slider\}/i.test(label.value) ? t("labelFormat", { tag: "${/slider}" }) : undefined)

  const nameError = computed(() => {
    if (!trimmedName.value) {
      return t("required", { field: t("name") })
    }

    return isSliderName(trimmedName.value) ? undefined : t("nameFormat")
  })

  // How calculations use it, or that it shares its value with a slider of the same name
  const nameHint = computed(() => props.usedNames.has(trimmedName.value.toLowerCase())
    ? t("nameShared", { name: trimmedName.value })
    : t("nameHint", { example: `\${calc:${trimmedName.value || "x"}*2}` }))

  function numberError(value: number | null, field: string): string | undefined {
    if (value === null || Number.isNaN(value)) {
      return t("required", { field })
    }

    return Math.abs(value) < MAX_SLIDER_NUMBER ? undefined : t("tooLarge")
  }

  const minError = computed(() => numberError(min.value, t("min")))
  const maxError = computed(() => numberError(max.value, t("max")) ?? (min.value !== null && max.value! <= min.value ? t("maxAboveMin") : undefined))
  const initialError = computed(() => numberError(initial.value, t("default")) ??
    ((min.value !== null && initial.value! < min.value) || (max.value !== null && initial.value! > max.value) ? t("defaultInRange") : undefined))

  const stepError = computed(() => numberError(step.value, t("step")) ?? (step.value! > 0 ? undefined : t("stepAboveZero")))

  const tag = computed(() => sliderTag({ name: trimmedName.value, min: min.value ?? 0, value: initial.value ?? 0, max: max.value ?? 0, step: step.value ?? 0 }, label.value.trim()))

  // The parser has the last word: the tag must be a slider and nothing else
  const valid = computed(() => [labelError, nameError, minError, maxError, initialError, stepError].every(error => !error.value) && isSliderOnly(tag.value))

  // The preview's slider has values of its own, apart from the note's
  provideSliders(undefined, () => [tag.value])

  function insert() {
    if (!valid.value) {
      return
    }

    emit("insert", tag.value)
    visible.value = false
  }
</script>

<style scoped>
  .slider-dialog__tag {
    font-family: ui-monospace, "Cascadia Mono", Consolas, monospace;
    font-size: 0.875em;
    overflow-wrap: anywhere;
  }
</style>

<i18n lang="json" locale="en">
{
  "title": "New slider",
  "label": "Label",
  "labelHint": "Shown above the slider. It may hold formats and calculations.",
  "labelFormat": "The label can't contain {tag}.",
  "name": "Name",
  "nameHint": "Calculations use the slider by its name: {example}",
  "nameShared": "Another slider of this note is called {name}: the two share one value.",
  "nameFormat": "Letters a–z, digits and _, starting with a letter.",
  "min": "Minimum",
  "default": "Default",
  "max": "Maximum",
  "step": "Step",
  "maxAboveMin": "Must be more than the minimum.",
  "defaultInRange": "Must be between the minimum and the maximum.",
  "stepAboveZero": "Must be more than 0.",
  "tooLarge": "The number is too large.",
  "preview": "Preview",
  "invalid": "Fix the fields above to see the slider.",
  "insert": "Insert"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Új csúszka",
  "label": "Felirat",
  "labelHint": "A csúszka fölött jelenik meg. Formázást és számítást is tartalmazhat.",
  "labelFormat": "A felirat nem tartalmazhatja ezt: {tag}.",
  "name": "Név",
  "nameHint": "A számítások a nevével használják a csúszkát: {example}",
  "nameShared": "A jegyzet egy másik csúszkájának is ez a neve ({name}): a kettő egy értéken osztozik.",
  "nameFormat": "Az a–z betűk, számjegyek és _, betűvel kezdve.",
  "min": "Legkisebb",
  "default": "Alapérték",
  "max": "Legnagyobb",
  "step": "Lépésköz",
  "maxAboveMin": "Nagyobbnak kell lennie a legkisebbnél.",
  "defaultInRange": "A legkisebb és a legnagyobb közé kell esnie.",
  "stepAboveZero": "Nagyobbnak kell lennie 0-nál.",
  "tooLarge": "A szám túl nagy.",
  "preview": "Előnézet",
  "invalid": "Javítsd a fenti mezőket a csúszka megjelenítéséhez.",
  "insert": "Beszúrás"
}
</i18n>
