<template>
  <v-dialog max-width="100%" width="600px">
    <template #activator="{ props: activatorProps }">
      <slot name="activator" :props="getActivatorProps(activatorProps)" />

      <v-btn
        v-if="!$slots.activator"
        color="error"
        prepend-icon="mdi-delete"
        :text="t('delete')"
        v-bind="getActivatorProps(activatorProps)"
      />
    </template>

    <template #default="{ isActive }">
      <v-card>
        <v-toolbar>
          <template #title>
            <slot name="title" />
            <span v-if="!$slots.title">{{ props.title }}</span>
          </template>

          <template #append>
            <v-btn flat icon="mdi-close" @click="emits('cancel'); isActive.value = false" />
          </template>
        </v-toolbar>

        <v-card-text style="white-space: pre-line">
          <slot />
        </v-card-text>

        <v-card-actions>
          <v-spacer />
          <v-btn :text="t('cancel')" variant="plain" @click="emits('cancel'); isActive.value = false" />

          <v-btn
            :color="props.confirmColor ?? 'error'"
            :prepend-icon="props.confirmIcon ?? 'mdi-delete'"
            :text="props.confirmText ?? t('delete')"
            variant="tonal"
            @click="emits('confirm'); isActive.value = false"
          />
        </v-card-actions>
      </v-card>
    </template>
  </v-dialog>
</template>

<script setup lang="ts">
  const { t } = useI18n()
  const props = defineProps<{
    title?: string
    confirmColor?: string
    confirmText?: string
    confirmIcon?: string
  }>()
  const emits = defineEmits<{
    (e: "confirm" | "cancel"): void
  }>()

  // Holding Ctrl, Shift, Alt or Meta confirms without showing the dialog
  function getActivatorProps(activatorProps: Record<string, unknown>) {
    return {
      ...activatorProps,
      onClick(e: MouseEvent | KeyboardEvent) {
        if (e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) {
          emits("confirm")
          return
        }

        (activatorProps.onClick as (event: MouseEvent | KeyboardEvent) => void)(e)
      }
    }
  }
</script>
