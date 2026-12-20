<template>
  <div
    ref="scroller"
    :aria-label="t('timeline')"
    class="history-timeline"
    role="radiogroup"
    @keydown="onKeydown"
    @scroll.passive="onScroll"
  >
    <div class="history-timeline__track d-flex">
      <!-- One segment a day, wide enough for its label -->
      <div v-for="day in days" :key="day.items[0]!.key" class="history-timeline__day d-flex flex-column">
        <div class="history-timeline__label text-body-small text-medium-emphasis text-truncate">{{ day.label }}</div>

        <div class="d-flex justify-center">
          <button
            v-for="item in day.items"
            :key="item.key"
            :aria-checked="item.key === modelValue"
            :aria-label="item.label"
            class="history-timeline__button d-flex align-center justify-center"
            :class="{ 'history-timeline__button--selected': item.key === modelValue }"
            role="radio"
            :tabindex="item.key === modelValue ? 0 : -1"
            type="button"
            @click="modelValue = item.key"
          >
            <span
              class="history-timeline__dot"
              :class="{ 'history-timeline__dot--hollow': item.color === null }"
              :style="item.color === null ? undefined : { backgroundColor: item.color }"
            />
          </button>
        </div>
      </div>
    </div>
  </div>
</template>

<script lang="ts">
  /**
   * A dot of the timeline.
   */
  export interface TimelineItem {
    key: string
    // The device's colour; null draws a hollow dot
    color: string | null
    // Read by screen readers
    label: string
    // The day it belongs to; consecutive dots of the same day share one label
    day: string
  }
</script>

<script setup lang="ts">
  // A long history draws its newest dots, and this many more each time the user scrolls near the left end
  const DRAW_STEP = 300
  const DRAW_MORE_WITHIN = 400

  const props = defineProps<{
    // The keys of the dots, oldest first
    keys: string[]
    // Makes a dot when it is drawn
    itemOf: (key: string) => TimelineItem
  }>()

  // The selected dot's key
  const modelValue = defineModel<string | undefined>({ required: true })

  const { t } = useI18n()
  const scroller = useTemplateRef("scroller")

  // The oldest dot the user scrolled to. Kept by its key, so dots that arrive at either end don't move the ones on screen
  const oldestKey = ref<string>()
  const start = computed(() => {
    const newest = Math.max(0, props.keys.length - DRAW_STEP)
    const reached = oldestKey.value === undefined ? -1 : props.keys.indexOf(oldestKey.value)
    return reached === -1 ? newest : Math.min(reached, newest)
  })
  const drawnKeys = computed(() => props.keys.slice(start.value))

  function onScroll() {
    if (start.value > 0 && scroller.value && scroller.value.scrollLeft < DRAW_MORE_WITHIN) {
      oldestKey.value = props.keys[Math.max(0, start.value - DRAW_STEP)]
    }
  }

  // Dots added at the left end would push the others to the right
  watch(() => drawnKeys.value[0], async() => {
    const element = scroller.value
    if (!element) {
      return
    }

    const fromEnd = element.scrollWidth - element.scrollLeft
    await nextTick()
    element.scrollLeft = element.scrollWidth - fromEnd
  }, { flush: "pre" })

  const days = computed(() => {
    const result: { label: string, items: TimelineItem[] }[] = []
    for (const item of drawnKeys.value.map(key => props.itemOf(key))) {
      const last = result.at(-1)
      if (last?.label === item.day) {
        last.items.push(item)
      } else {
        result.push({ label: item.day, items: [item] })
      }
    }

    return result
  })

  // The newest dot is at the right end: keep it in view while it is the selected one
  watch(() => props.keys.at(-1), async() => {
    if (modelValue.value === props.keys.at(-1)) {
      await nextTick()
      scroller.value?.scrollTo({ left: scroller.value.scrollWidth })
    }
  }, { immediate: true, flush: "post" })

  // Arrow keys, Home and End move the selection, as in any radio group
  function onKeydown(event: KeyboardEvent) {
    const current = drawnKeys.value.indexOf(modelValue.value ?? "")
    const last = drawnKeys.value.length - 1
    const target = { ArrowLeft: current - 1, ArrowRight: current + 1, Home: 0, End: last }[event.key]
    if (target === undefined || target < 0 || target > last) {
      return
    }

    event.preventDefault()
    modelValue.value = drawnKeys.value[target]
    const button = scroller.value?.querySelectorAll("button")[target]
    button?.focus()
    button?.scrollIntoView({ block: "nearest", inline: "nearest" })
  }
</script>

<style scoped>
  .history-timeline {
    overflow-x: auto;
    scrollbar-width: thin;
  }

  /* At least as wide as the page, so the line runs across it, with the newest dot at the right end */
  .history-timeline__track {
    justify-content: flex-end;
    min-width: 100%;
    padding: 0 8px;
    position: relative;
    width: max-content;
  }

  /* The line the dots sit on, through the middle of the buttons */
  .history-timeline__track::before {
    background-color: rgba(var(--v-border-color), var(--v-border-opacity));
    bottom: 20px;
    content: "";
    height: 2px;
    left: 8px;
    position: absolute;
    right: 8px;
  }

  /* A day with one dot still has room for its label; a line marks where each day starts */
  .history-timeline__day {
    border-inline-start: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
    min-width: 64px;
  }

  .history-timeline__day:first-child {
    border-inline-start: none;
  }

  .history-timeline__label {
    height: 20px;
    padding-inline: 6px;
  }

  /* Vuetify doesn't reset buttons: without this the browser draws its own face and border */
  .history-timeline__button {
    appearance: none;
    background: none;
    border: none;
    border-radius: 50%;
    padding: 0;
    height: 40px;
    position: relative;
    width: 36px;
  }

  .history-timeline__button:focus-visible {
    outline: 2px solid rgb(var(--v-theme-primary));
    outline-offset: -2px;
  }

  .history-timeline__dot {
    border-radius: 50%;
    height: 14px;
    transition: transform 0.1s;
    width: 14px;
  }

  .history-timeline__dot--hollow {
    background-color: rgb(var(--v-theme-surface));
    border: 2px solid rgb(var(--v-theme-on-surface));
  }

  .history-timeline__button:hover .history-timeline__dot {
    transform: scale(1.25);
  }

  .history-timeline__button--selected .history-timeline__dot {
    box-shadow: 0 0 0 3px rgb(var(--v-theme-surface)), 0 0 0 5px rgb(var(--v-theme-on-surface));
    transform: scale(1.3);
  }
</style>

<i18n lang="json" locale="en">
{
  "timeline": "Changes, oldest first"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "timeline": "Változások, a legrégebbi elöl"
}
</i18n>
