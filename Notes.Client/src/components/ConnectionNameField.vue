<template>
  <ItemNameField v-model="model" :hint="t('hint')" :label="t('name')" />
</template>

<script setup lang="ts">
  const model = defineModel<string>({ required: true })

  const { t } = useI18n()
</script>

<i18n lang="json" locale="en">
{
  "name": "Name of the connection",
  "hint": "Its changes show up in History under this name"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "name": "A kapcsolat neve",
  "hint": "A módosításai ezen a néven jelennek meg az Előzményekben"
}
</i18n>
