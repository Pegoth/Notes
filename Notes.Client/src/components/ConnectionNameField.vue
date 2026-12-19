<template>
  <v-text-field
    v-model="model"
    :counter="MAX_LENGTH"
    :hint="t('hint')"
    :label="t('name')"
    persistent-hint
    prepend-inner-icon="mdi-label-outline"
    :rules="rules"
  />
</template>

<script setup lang="ts">
  const MAX_LENGTH = 100

  const model = defineModel<string>({ required: true })

  const { t } = useI18n()

  // The server's rules: 1 to 100 characters after trimming, without control characters
  const rules = [
    (value: string) => !!value.trim() || t("required", { field: t("name") }),
    (value: string) => (value.trim().length <= MAX_LENGTH && !/\p{Cc}/u.test(value)) || t("format", { max: MAX_LENGTH })
  ]
</script>

<i18n lang="json" locale="en">
{
  "name": "Name of the connection",
  "hint": "Its changes show up in History under this name",
  "format": "The name can be at most {max} characters long and can't contain control characters."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "name": "A kapcsolat neve",
  "hint": "A módosításai ezen a néven jelennek meg az Előzményekben",
  "format": "A név legfeljebb {max} karakter hosszú lehet, és nem tartalmazhat vezérlőkaraktereket."
}
</i18n>
