<template>
  <component
    :is="inline ? 'span' : 'div'"
    v-if="mobile"
    :id="id"
    @click.capture="onClick"
    @contextmenu="longPress($event)"
    @pointercancel="cancelPress"
    @pointerdown="longPressStart($event)"
    @pointerleave="cancelPress"
    @pointerup="longPressEnd($event)"
  >
    <slot name="activator" />
    <!-- Made on the first press: a note can have thousands of links -->
    <template v-if="pressed">
      <v-overlay v-model="visible" />

      <v-menu
        v-model="visible"
        :activator="`#${id}>*`"
        class="non-full-width"
        :location="location"
        :open-on-click="false"
        :open-on-focus="false"
        :open-on-hover="false"
      >
        <v-card
          class="pa-2 tooltip"
          :max-width="maxWidth"
          :theme="appStore.theme"
          width="fit-content"
          @click="visible = false"
        >
          <slot v-if="$slots.default" />

          <span v-else>
            {{ text }}
          </span>
        </v-card>
      </v-menu>
    </template>
  </component>

  <v-tooltip v-else :location="location" :max-width="maxWidth">
    <template #activator="{ props: tooltipProps }">
      <slot name="activator" :props="tooltipProps" />
    </template>

    <div v-if="$slots.default" class="tooltip">
      <slot />
    </div>

    <span v-else class="tooltip">
      {{ text }}
    </span>
  </v-tooltip>
</template>

<script setup lang="ts">
  import { type Anchor, useDisplay } from "vuetify/framework"
  import { useAppStore } from "@/stores/app.ts"

  const props = defineProps<{
    location?: Anchor
    text?: string
    maxWidth?: number
    // The activator is a part of a text (a link), which stays on its line. A right click keeps the browser's menu, and a click that ends a long press does nothing.
    inline?: boolean
  }>()

  const appStore = useAppStore()
  const { mobile } = useDisplay()
  const visible = ref(false)
  const pressed = ref(false)
  const timeout = ref<number>()
  const id = useId()
  // The press that started on the activator, and whether it opened the tooltip
  interface Press {
    type: string
    opened: boolean
  }

  let press: Press | undefined

  function longPressStart(event: PointerEvent) {
    if (!mobile.value) return
    press = undefined
    if (props.inline && event.button !== 0) return
    event.preventDefault()
    event.stopPropagation()
    clearTimeout(timeout.value)
    visible.value = false
    const current: Press = { type: event.pointerType, opened: false }
    press = current
    pressed.value = true
    timeout.value = window.setTimeout(() => {
      visible.value = true
      timeout.value = undefined
      current.opened = true
    }, 500)
  }

  function longPressEnd(event: PointerEvent) {
    // The end of a drag that started elsewhere isn't ours
    if (!mobile.value || !press) return
    event.preventDefault()
    event.stopPropagation()
    if (timeout.value) {
      cancelPress()
      visible.value = false
    }
  }

  // The finger started to scroll, or the mouse left
  function cancelPress() {
    clearTimeout(timeout.value)
    timeout.value = undefined
  }

  function longPress(event: MouseEvent) {
    if (!mobile.value || (props.inline && press?.type !== "touch")) return
    event.preventDefault()
    event.stopPropagation()
  }

  function onClick(event: MouseEvent) {
    if (props.inline && press?.opened) {
      event.preventDefault()
      event.stopPropagation()
    }

    press = undefined
  }

  onBeforeUnmount(cancelPress)
</script>

<style>
  /* A long address has no spaces to break at */
  .tooltip {
    overflow-wrap: anywhere;
    white-space: pre-line;
  }

  .v-theme--dark.v-tooltip.v-overlay > .v-overlay__content {
    background: white;
    color: black;
  }

  .v-theme--light.v-tooltip.v-overlay > .v-overlay__content {
    background: black;
    color: white;
  }
</style>
