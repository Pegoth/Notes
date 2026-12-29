<template>
  <!-- As wide as the three characters it was typed as, so text that is lined up with spaces stays so. stop: a click on a card opens the note, and one on a checklist entry's text ticks the entry. -->
  <span
    v-if="readonly"
    :aria-checked="checked"
    :aria-label="t('done')"
    aria-readonly="true"
    class="tick-box"
    role="checkbox"
  ><v-icon :icon="icon" /></span>

  <button
    v-else
    :aria-checked="checked"
    :aria-label="t('done')"
    class="tick-box tick-box--button"
    role="checkbox"
    type="button"
    @click.stop="emit('toggle')"
  ><v-icon :icon="icon" /></button>
</template>

<script setup lang="ts">
  const props = defineProps<{
    checked: boolean
    // Shows the state only
    readonly?: boolean
  }>()

  const emit = defineEmits<{
    toggle: []
  }>()

  const { t } = useI18n()
  const icon = computed(() => props.checked ? "mdi-checkbox-marked-outline" : "mdi-checkbox-blank-outline")
</script>

<style scoped>
  /* As high as a line, so its line doesn't get higher than the others */
  .tick-box {
    align-items: center;
    display: inline-flex;
    height: 1lh;
    justify-content: center;
    vertical-align: top;
    width: 3ch;
  }

  .tick-box > :deep(.v-icon) {
    font-size: 1.25em;
  }

  .tick-box--button {
    background: none;
    border: 0;
    border-radius: 50%;
    color: inherit;
    cursor: pointer;
    font: inherit;
    padding: 0;
  }

  @media (hover: hover) {
    .tick-box--button:hover {
      background-color: rgba(var(--v-theme-on-surface), var(--v-hover-opacity));
    }
  }

  .tick-box--button:focus-visible {
    outline: 2px solid currentcolor;
  }
</style>

<i18n lang="json" locale="en">
{
  "done": "Done"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "done": "Kész"
}
</i18n>
