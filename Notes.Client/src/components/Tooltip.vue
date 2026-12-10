<template>
  <div
    v-if="mobile"
    :id="id"
    @contextmenu="longPress($event)"
    @pointerdown="longPressStart($event)"
    @pointerup="longPressEnd($event)"
  >
    <slot name="activator" />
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
  </div>

  <v-tooltip v-else :location="location" :max-width="maxWidth">
    <template #activator="{ props }">
      <slot name="activator" :props="props" />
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

  defineProps<{
    location?: Anchor
    text?: string
    maxWidth?: number
  }>()

  const appStore = useAppStore()
  const { mobile } = useDisplay()
  const visible = ref(false)
  const timeout = ref<number>()
  const id = useId()

  function longPressStart(event: PointerEvent | MouseEvent) {
    if (!mobile.value) return
    event.preventDefault()
    event.stopPropagation()
    visible.value = false
    timeout.value = window.setTimeout(() => {
      visible.value = true
      timeout.value = undefined
    }, 500)
  }

  function longPressEnd(event: PointerEvent | MouseEvent) {
    if (!mobile.value) return
    event.preventDefault()
    event.stopPropagation()
    if (timeout.value) {
      clearTimeout(timeout.value)
      visible.value = false
      timeout.value = undefined
    }
  }

  function longPress(event: PointerEvent | MouseEvent) {
    if (!mobile) return
    event.preventDefault()
    event.stopPropagation()
  }
</script>

<style>
  .tooltip {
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
