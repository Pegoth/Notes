<template>
  <v-text-field
    v-model="model"
    :counter="MAX_LENGTH"
    :hint="hint"
    :label="label"
    persistent-hint
    prepend-inner-icon="mdi-label-outline"
    :rules="rules"
  />
</template>

<script setup lang="ts">
  // The name of something the user added: a connected app or a passkey
  const MAX_LENGTH = 100

  const model = defineModel<string>({ required: true })

  const props = defineProps<{
    label: string
    hint: string
  }>()

  const { t } = useI18n()

  // The server's rules (ItemNameAttribute): 1 to 100 characters after trimming, without control characters
  const rules = computed(() => [
    (value: string) => !!value.trim() || t("required", { field: props.label }),
    (value: string) => (value.trim().length <= MAX_LENGTH && !/\p{Cc}/u.test(value)) || t("format", { max: MAX_LENGTH })
  ])
</script>

<i18n lang="json" locale="en">
{
  "format": "The name can be at most {max} characters long and can't contain control characters."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "format": "A név legfeljebb {max} karakter hosszú lehet, és nem tartalmazhat vezérlőkaraktereket."
}
</i18n>
