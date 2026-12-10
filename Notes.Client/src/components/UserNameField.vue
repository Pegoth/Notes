<template>
  <v-text-field
    v-model="model"
    autocomplete="username"
    :label="fieldLabel"
    prepend-inner-icon="mdi-account-key"
    :rules="rules"
  />
</template>

<script setup lang="ts">
  const model = defineModel<string>({ required: true })

  const props = defineProps<{
    label?: string
    // A user name being set: 1 to 64 characters after trimming, without control characters, as on the server
    isNew?: boolean
  }>()

  const { t } = useI18n()
  const fieldLabel = computed(() => props.label ?? t("userName"))

  const rules = computed(() => [
    (value: string) => !!value.trim() || t("required", { field: fieldLabel.value }),
    (value: string) => !props.isNew || (value.trim().length <= 64 && !/\p{Cc}/u.test(value)) || t("format", { max: 64 })
  ])
</script>

<i18n lang="json" locale="en">
{
  "userName": "User name",
  "format": "The user name can be at most {max} characters long and can't contain control characters."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "userName": "Felhasználónév",
  "format": "A felhasználónév legfeljebb {max} karakter hosszú lehet, és nem tartalmazhat vezérlőkaraktereket."
}
</i18n>
