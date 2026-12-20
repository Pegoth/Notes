<template>
  <!-- A setting with its value and its buttons, which wrap under the text when they don't fit beside it -->
  <div class="d-flex align-center ga-8 px-4 py-2">
    <v-icon class="settings-row__icon flex-shrink-0" :icon="icon" />

    <div class="settings-row__content d-flex flex-wrap align-center ga-2">
      <div class="settings-row__text">
        <div class="text-body-large">{{ title }}</div>
        <div v-if="subtitle" class="settings-row__subtitle text-body-medium text-medium-emphasis">{{ subtitle }}</div>
      </div>

      <div class="d-flex flex-wrap justify-end ms-auto">
        <slot />
      </div>
    </div>
  </div>
</template>

<script setup lang="ts">
  defineProps<{
    icon: string
    title: string
    subtitle?: string
  }>()
</script>

<style scoped>
  .settings-row__icon {
    opacity: var(--v-medium-emphasis-opacity);
  }

  .settings-row__content {
    flex: 1 1 0;
    min-width: 0;
  }

  .settings-row__text {
    flex: 1 1 140px;
    min-width: 0;
  }

  .settings-row__subtitle {
    overflow-wrap: anywhere;
  }
</style>
